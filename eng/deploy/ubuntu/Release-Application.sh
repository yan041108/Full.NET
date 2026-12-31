#!/usr/bin/env bash
# 普通角色发布：一次冻结/渲染，批量按迁移、Worker、API 推进；不自动回滚业务状态。
set -Eeuo pipefail
umask 077
[[ $EUID == 0 ]] || exit 2
(( $# >= 2 )) || { echo '用法：Release-Application.sh CHART ROLE [MODE] [--relational-evidence DIR] [--relational-backup DIR]；批量可追加 --expected-plan FILE、--candidate-evidence FILE' >&2; exit 2; }
script_directory=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd -P)
chart=$1
role=$2
requested_role=$role
[[ $role == migrator || $role == worker || $role == api || $role == all ]] || exit 2
shift 2
mode=''
if (( $# )); then
  case "$1" in
    ''|--plan|--ordinary-upgrade) mode=$1; shift ;;
  esac
fi
expected_plan=''
candidate_evidence=''
relational_evidence=''
relational_backup=''
while (( $# )); do
  [[ $# -ge 2 && -n $2 ]] || exit 2
  case "$1" in
    --expected-plan) [[ $role == all && -z $expected_plan ]] || exit 2; expected_plan=$2 ;;
    --candidate-evidence) [[ $role == all && -z $candidate_evidence ]] || exit 2; candidate_evidence=$2 ;;
    --relational-evidence) [[ -z $relational_evidence ]] || exit 2; relational_evidence=$2 ;;
    --relational-backup) [[ ( $role == all || $role == migrator ) && -z $relational_backup ]] || exit 2; relational_backup=$2 ;;
    *) exit 2 ;;
  esac
  shift 2
done
[[ -z $mode || $mode == --plan || ( $role == all && $mode == --ordinary-upgrade ) ]] || exit 2
[[ $role != all || $mode == --plan || $mode == --ordinary-upgrade ]] || { echo '批量须明确 --plan 或 --ordinary-upgrade；报表格式切版仍走专用门禁。' >&2; exit 2; }
[[ -d $chart && -f $chart/Chart.yaml ]] || { echo '候选 Chart 目录无效。' >&2; exit 2; }
plan=false
if [[ $mode == --plan ]]; then plan=true; fi
roles=("$role")
if [[ $role == all ]]; then roles=(migrator worker api); fi
export KUBECONFIG=/etc/rancher/k3s/k3s.yaml
exec 9>/run/fullnet-release.lock
flock -n 9 || { echo '已有发布正在执行。' >&2; exit 1; }
work=$(mktemp -d /run/fullnet-release-XXXXXX)
restore_required=false
original=''
action=''
chart_digest=''
chart_content_digest=''
failure_logs=()
completed_roles=()
values_digest_json=''
candidate_image_tag_json=null
candidate_image_digests_json=null
expected_plan_matched=null
candidate_evidence_matched=null
candidate_evidence_sha_json=null
release_gate_json=null
release_backup_json=null

roles_json() {
  local separator=''
  printf '['
  for member in "$@"; do printf '%s"%s"' "$separator" "$member"; separator=','; done
  printf ']'
}

perform() {
  local phase=$1
  shift
  last_output="$work/$phase.log"
  if "$@" > "$last_output" 2>&1; then return 0; fi
  failure_logs+=("$last_output")
  echo "发布阶段失败：$phase" >&2
  return 1
}

gate_failure() {
  printf '%s\n' "$2" > "$work/$1.log"
  failure_logs+=("$work/$1.log")
  echo "$2" >&2
  return 1
}

restore_ddl() {
  [[ $restore_required == true ]] || return 0
  perform ddl-restore timeout --foreground --kill-after=5s 30s mysql --connect-timeout=5 --protocol=socket -uroot \
    -e "SET GLOBAL log_bin_trust_function_creators=$original;" || return 1
  perform ddl-restored-value timeout --foreground --kill-after=5s 30s mysql --connect-timeout=5 --protocol=socket -uroot \
    -NBe 'SELECT @@GLOBAL.log_bin_trust_function_creators;' || return 1
  [[ $(< "$last_output") == "$original" ]] || { gate_failure ddl-restore-value 'MySQL 临时 DDL 设置未恢复原值。'; return 1; }
  restore_required=false
}

finish() {
  local result=$?
  trap - EXIT
  if ! restore_ddl; then result=1; fi
  # 工作目录仅由本次 mktemp 创建；失败只保留有界原始诊断，不保留 values 或候选副本。
  if [[ ! -d $work || -L $work || $work != /run/fullnet-release-* ]]; then exit 1; fi
  if [[ $result == 0 ]]; then
    if ! rm -rf -- "$work"; then result=1; fi
  else
    if [[ ${#failure_logs[@]} == 0 ]]; then
      printf '发布中断或前置校验未完成。\n' > "$work/interrupted.log"
      failure_logs+=("$work/interrupted.log")
    fi
    for file in "$work"/*; do
      keep=false
      for diagnostic in "${failure_logs[@]}"; do [[ $file != "$diagnostic" ]] || keep=true; done
      if [[ $keep == true ]]; then
        if head -c 65536 "$file" > "$file.partial" && mv -- "$file.partial" "$file"; then chmod 0600 "$file"; else result=1; fi
      else
        rm -f -- "$file" || result=1
      fi
    done
    echo "发布未完成，私有诊断目录：$work" >&2
  fi
  if [[ $result != 0 ]]; then
    printf '{"status":"failed","requestedRole":"%s","completedRoles":%s,"ddlRestorePending":%s}\n' \
      "$requested_role" "$(roles_json "${completed_roles[@]}")" "$restore_required" >&2
  fi
  if [[ $result == 0 ]]; then
    printf '{"schemaVersion":1,"role":"%s","roles":%s,"completedRoles":%s,"namespace":"fullnet-production","action":"%s","chartSha256":"%s","chartContentSha256":"%s","valuesSha256":{%s},"candidateImageTag":%s,"candidateImageDigests":%s,"expectedPlanMatched":%s,"candidateEvidenceMatched":%s,"candidateEvidenceSha256":%s,"releaseEvidence":%s,"relationalBackup":%s}\n' \
      "$requested_role" "$(roles_json "${roles[@]}")" "$(roles_json "${completed_roles[@]}")" "$action" "$chart_digest" "$chart_content_digest" "$values_digest_json" "$candidate_image_tag_json" "$candidate_image_digests_json" "$expected_plan_matched" "$candidate_evidence_matched" "$candidate_evidence_sha_json" "$release_gate_json" "$release_backup_json"
  fi
  exit "$result"
}
trap finish EXIT
trap 'exit 143' TERM INT

if [[ -n $candidate_evidence ]]; then
  # 只冻结 root 控制的普通回执；一致性结果不能转化成权限或现场通过。
  perform candidate-evidence-freeze python3 - "$candidate_evidence" "$work/candidate-evidence.json" <<'PY'
import hashlib,json,math,os,re,stat,sys
def unique(pairs):
    value={}
    for key,item in pairs:
        if key in value: raise ValueError()
        value[key]=item
    return value
def invalid(_value): raise ValueError()
def finite(value):
    result=float(value)
    if not math.isfinite(result): raise ValueError()
    return result
try:
    descriptor=os.open(sys.argv[1],os.O_RDONLY|os.O_NOFOLLOW|os.O_NONBLOCK)
    with os.fdopen(descriptor,'rb') as stream:
        info=os.fstat(stream.fileno())
        if not stat.S_ISREG(info.st_mode) or info.st_uid!=os.geteuid() or info.st_nlink!=1 or info.st_mode&0o022 or not 0<info.st_size<=65536: raise ValueError()
        content=stream.read(65537)
        if len(content)!=info.st_size: raise ValueError()
    value=json.loads(content,object_pairs_hook=unique,parse_constant=invalid,parse_float=finite)
    if not isinstance(value,dict) or type(value.get('schemaVersion')) is not int or value['schemaVersion']!=1 or value.get('status')!='consistent': raise ValueError()
    source=value.get('sourceCommit')
    if not isinstance(source,str) or not re.fullmatch(r'[0-9a-f]{40}',source): raise ValueError()
    if not all(value.get(key) is False for key in ('receiptAuthenticityVerified','deploymentAuthorized','deploymentVerified','businessHostPipelineVerified','externalChannelsVerified','capacityVerified')): raise ValueError()
    for key,pattern in (('packagingCommit',r'[0-9a-f]{40}'),('ociRunId',r'[1-9][0-9]{0,14}'),('candidateReceiptSha256',r'sha256:[0-9a-f]{64}')):
        if not isinstance(value.get(key),str) or not re.fullmatch(pattern,value[key]): raise ValueError()
    roles=value.get('roles')
    if not isinstance(roles,dict) or set(roles)!={'api','worker','migrator'}: raise ValueError()
    digests={}
    for role,item in roles.items():
        if not isinstance(item,dict) or not isinstance(item.get('manifestDigest'),str) or not re.fullmatch(r'sha256:[0-9a-f]{64}',item['manifestDigest']): raise ValueError()
        digests[role]=item['manifestDigest']
    with open(sys.argv[2],'x',encoding='utf-8') as output:
        json.dump({'sourceCommit':source,'digests':digests},output,sort_keys=True,separators=(',',':'))
    print(json.dumps(hashlib.sha256(content).hexdigest()))
except (OSError,ValueError,TypeError,RecursionError):
    print('候选一致性回执无效或文件权限不安全。',file=sys.stderr)
    sys.exit(1)
PY
  candidate_evidence_sha_json=$(< "$last_output")
fi

if [[ -n $expected_plan ]]; then
  # 预期回执只表示输入一致性，不是权限或签名；在读取候选前冻结受保护的普通文件。
  perform expected-plan-freeze python3 - "$expected_plan" "$work/expected-plan.json" <<'PY'
import json,os,re,stat,sys
def unique(pairs):
    value={}
    for key,item in pairs:
        if key in value: raise ValueError()
        value[key]=item
    return value
def invalid(_value): raise ValueError()
try:
    descriptor=os.open(sys.argv[1],os.O_RDONLY|os.O_NOFOLLOW|os.O_NONBLOCK)
    with os.fdopen(descriptor,'rb') as stream:
        info=os.fstat(stream.fileno())
        if not stat.S_ISREG(info.st_mode) or info.st_uid!=os.geteuid() or info.st_nlink!=1 or info.st_mode&0o022 or not 0<info.st_size<=65536: raise ValueError()
        content=stream.read(65537)
        if len(content)!=info.st_size: raise ValueError()
    value=json.loads(content,object_pairs_hook=unique,parse_constant=invalid)
    if not isinstance(value,dict) or type(value.get('schemaVersion')) is not int or value['schemaVersion']!=1: raise ValueError()
    if value.get('role')!='all' or value.get('roles')!=['migrator','worker','api'] or value.get('completedRoles')!=[] or value.get('action')!='plan' or value.get('namespace')!='fullnet-production': raise ValueError()
    hashes=value.get('valuesSha256')
    if not isinstance(hashes,dict) or set(hashes)!={'common','migrator','worker','api'}: raise ValueError()
    if not all(isinstance(item,str) and re.fullmatch('[0-9a-f]{64}',item) for item in [value.get('chartContentSha256'),*hashes.values()]): raise ValueError()
    tag=value.get('candidateImageTag')
    if not isinstance(tag,str) or not re.fullmatch(r'[A-Za-z0-9_][A-Za-z0-9_.-]{0,127}',tag) or tag.lower()=='latest': raise ValueError()
    digests=value.get('candidateImageDigests')
    if digests is not None and (not isinstance(digests,dict) or set(digests)!={'api','worker','migrator'} or not all(isinstance(item,str) and re.fullmatch(r'sha256:[0-9a-f]{64}',item) for item in digests.values())): raise ValueError()
    with open(sys.argv[2],'x',encoding='utf-8') as output: json.dump(value,output,separators=(',',':'))
except (OSError,ValueError,TypeError):
    print('预期 plan 回执无效或文件权限不安全。',file=sys.stderr)
    sys.exit(1)
PY
fi

perform common-values cp -- /etc/fullnet/release/common.json "$work/common.json"
for role in "${roles[@]}"; do
  perform "$role-values" cp -- "/etc/fullnet/release/$role.json" "$work/$role.json"
done
if [[ $requested_role == all ]]; then
  # 批量共用一个候选；禁止角色覆盖成不同版本，且不依赖 Chart 的隐含默认镜像标签。
  perform batch-image-version python3 - "$work/common.json" "$work/migrator.json" "$work/worker.json" "$work/api.json" <<'PY'
import json,re,sys
def unique_object(pairs):
    result={}
    for key,value in pairs:
        if key in result: raise ValueError()
        result[key]=value
    return result
def invalid_constant(_value):
    raise ValueError()
try:
    documents=[]
    for filename in sys.argv[1:]:
        with open(filename, encoding='utf-8') as stream:
            content=stream.read(1048577)
        if len(content)>1048576: raise ValueError()
        document=json.loads(content,object_pairs_hook=unique_object,parse_constant=invalid_constant)
        if not isinstance(document,dict) or not isinstance(document.get('image',{}),dict): raise ValueError()
        documents.append(document.get('image',{}))
    identities=[]
    selected_digests={}
    for role,overlay in zip(('migrator','worker','api'),documents[1:]):
        image={**documents[0],**overlay}
        tag=image.get('tag')
        if not isinstance(tag,str) or not re.fullmatch(r'[A-Za-z0-9_][A-Za-z0-9_.-]{0,127}',tag) or tag.lower()=='latest': raise ValueError()
        identity=(image.get('registry',''),image.get('repository'),tag)
        if any(value is not None and not isinstance(value,str) for value in identity): raise ValueError()
        identities.append(identity)
        maps=[]
        for document in (documents[0],overlay):
            digests=document.get('digests',{})
            if not isinstance(digests,dict) or set(digests)-{'api','worker','migrator'}: raise ValueError()
            if not all(isinstance(value,str) and (not value or re.fullmatch(r'sha256:[0-9a-f]{64}',value)) for value in digests.values()): raise ValueError()
            maps.append(digests)
        selected_digests[role]={**maps[0],**maps[1]}.get(role,'')
    if len(set(identities))!=1: raise ValueError()
    # 批量要么全部固定角色摘要，要么沿用显式 tag；禁止把两种身份混成一批。
    if any(selected_digests.values()) and not all(selected_digests.values()): raise ValueError()
    print(json.dumps(identities[0][2]))
    print(json.dumps(selected_digests if all(selected_digests.values()) else None,sort_keys=True))
except (ValueError,TypeError,OSError):
    print('批量 values 必须解析为同一 registry/repository/tag，禁止 latest；摘要须为合法 sha256 且三个角色同时固定。',file=sys.stderr)
    sys.exit(1)
PY
  # 只保存已通过格式与一致性检查的 JSON 字符串；暂存清理后仍可签发相同候选回执。
  mapfile -t image_identity_json < "$last_output"
  [[ ${#image_identity_json[@]} == 2 ]] || exit 1
  candidate_image_tag_json=${image_identity_json[0]}
  candidate_image_digests_json=${image_identity_json[1]}
fi
perform package timeout --foreground --kill-after=5s 60s helm package "$chart" --destination "$work"
shopt -s nullglob
packages=("$work"/*.tgz)
[[ ${#packages[@]} == 1 && -f ${packages[0]} && ! -L ${packages[0]} ]] || { gate_failure package-file '必须得到唯一候选 Chart 包。'; exit 1; }
package=${packages[0]}
chart_digest=$(sha256sum "$package")
chart_digest=${chart_digest%% *}
perform chart-content python3 - "$package" <<'PY'
import hashlib,json,sys,tarfile
try:
    manifest={}
    with tarfile.open(sys.argv[1],'r:gz') as archive:
        for member in archive:
            if member.isdir(): continue
            if not member.isfile() or member.name in manifest: raise ValueError()
            if member.name.startswith('/') or any(part in ('','.', '..') for part in member.name.split('/')): raise ValueError()
            if len(manifest)>=4096 or member.size>16777216: raise ValueError()
            content=archive.extractfile(member)
            digest=hashlib.sha256()
            size=0
            while chunk:=content.read(65536):
                size+=len(chunk)
                digest.update(chunk)
            if size!=member.size: raise ValueError()
            manifest[member.name]={'size':size,'sha256':digest.hexdigest()}
    if not manifest: raise ValueError()
    # 路径与原始文件字节纳入身份；忽略 tar/gzip 的打包时间、属主及权限元数据。
    canonical=json.dumps(manifest,sort_keys=True,separators=(',',':'),ensure_ascii=True).encode('ascii')
    print(hashlib.sha256(canonical).hexdigest())
except (OSError,ValueError,tarfile.TarError,EOFError):
    print('候选 Chart 内容不能生成稳定身份。',file=sys.stderr)
    sys.exit(1)
PY
chart_content_digest=$(< "$last_output")
frozen_files=("$package" "$work/common.json")
if [[ -n $candidate_evidence ]]; then frozen_files+=("$work/candidate-evidence.json"); fi
if [[ -n $expected_plan ]]; then frozen_files+=("$work/expected-plan.json"); fi
values_digest=$(sha256sum "$work/common.json")
values_digest_json="\"common\":\"${values_digest%% *}\""
for role in "${roles[@]}"; do
  frozen_files+=("$work/$role.json")
  values_digest=$(sha256sum "$work/$role.json")
  values_digest_json+=",\"$role\":\"${values_digest%% *}\""
done
perform frozen-digests sha256sum "${frozen_files[@]}"
digest_file=$last_output

verify_frozen() {
  perform frozen-inputs sha256sum --check "$digest_file"
}

select_values() {
  # 每个 Release 强制生产及单一角色，不能由原 values 同时启用其他宿主。
  values=(-f "$work/common.json" -f "$work/$role.json" --set production=true \
    --set roles.api=false,roles.worker=false,roles.migrator=false --set "roles.$role=true")
}

for role in "${roles[@]}"; do
  verify_frozen
  select_values
  perform "$role-render" timeout --foreground --kill-after=5s 60s helm template "fullnet-$role" "$package" \
    --namespace fullnet-production "${values[@]}"
done
verify_frozen
# 以冻结输入生成的工作负载为准，在备份或 Helm 更新之前统一核对两库回执。
gate_args=(--root-owned)
if [[ -n $relational_evidence ]]; then gate_args+=(--evidence "$relational_evidence"); fi
if [[ $candidate_image_tag_json != null ]]; then gate_args+=(--tag "${candidate_image_tag_json:1:-1}"); fi
for role in "${roles[@]}"; do gate_args+=(--rendered "$role" "$work/$role-render.log"); done
perform relational-release-evidence python3 -IB "$script_directory/Verify-RelationalRelease.py" "${gate_args[@]}"
release_gate_json=$(< "$last_output")
release_provider=$(python3 -c 'import json,sys; print(json.loads(sys.argv[1])["provider"])' "$release_gate_json")
if [[ -n $candidate_evidence ]]; then
  perform candidate-evidence-match python3 - "$work/candidate-evidence.json" "$candidate_image_tag_json" "$candidate_image_digests_json" <<'PY'
import json,pathlib,sys
try:
    expected=json.loads(pathlib.Path(sys.argv[1]).read_text())
    if expected['sourceCommit']!=json.loads(sys.argv[2]) or expected['digests']!=json.loads(sys.argv[3]): raise ValueError()
except (OSError,ValueError,KeyError):
    print('发布 tag 或三角色 manifest 摘要与已冻结的候选回执不一致。',file=sys.stderr)
    sys.exit(1)
PY
  candidate_evidence_matched=true
fi
if [[ -n $expected_plan ]]; then
  perform expected-plan-match python3 - "$work/expected-plan.json" "$chart_content_digest" "$candidate_image_tag_json" "$work" "$candidate_image_digests_json" "$release_gate_json" <<'PY'
import hashlib,json,pathlib,sys
try:
    expected=json.loads(pathlib.Path(sys.argv[1]).read_text())
    actual={name:hashlib.sha256((pathlib.Path(sys.argv[4])/(name+'.json')).read_bytes()).hexdigest() for name in ('common','migrator','worker','api')}
    if expected['chartContentSha256']!=sys.argv[2] or expected['candidateImageTag']!=json.loads(sys.argv[3]) or expected['valuesSha256']!=actual: raise ValueError()
    if expected.get('candidateImageDigests')!=json.loads(sys.argv[5]): raise ValueError()
    gate=json.loads(sys.argv[6])
    if gate['evidence'] is not None and expected.get('releaseEvidence')!=gate: raise ValueError()
except (OSError,ValueError,KeyError):
    print('当前候选或 values 与预期 plan 不一致。',file=sys.stderr)
    sys.exit(1)
PY
  expected_plan_matched=true
fi
if [[ $plan == true ]]; then action=plan; exit 0; fi

for role in "${roles[@]}"; do
  verify_frozen
  select_values
  if [[ $role == migrator ]]; then
    if [[ $release_provider == PostgreSql || $release_provider == Oracle ]]; then
      backup_args=(--rendered "$work/migrator-render.log")
      if [[ -n $relational_backup ]]; then backup_args+=(--directory "$relational_backup"); fi
      perform relational-backup python3 -IB "$script_directory/Relational-Backup.py" verify "${backup_args[@]}"
      release_backup_json=$(< "$last_output")
    else
      perform backup systemctl start fullnet-backup.service
      perform backup-result systemctl show fullnet-backup.service -p Result --value
      [[ $(< "$last_output") == success ]] || { gate_failure backup-result-value '备份服务没有成功完成。'; exit 1; }
    fi
  fi
  if [[ $role == migrator && $release_provider == MySql ]]; then
    perform ddl-original timeout --foreground --kill-after=5s 30s mysql --connect-timeout=5 --protocol=socket -uroot \
      -NBe 'SELECT @@GLOBAL.log_bin_trust_function_creators;'
    original=$(< "$last_output")
    [[ $original == 0 || $original == 1 ]] || { gate_failure ddl-original-value 'MySQL 临时 DDL 原值无效。'; exit 1; }
    # 在 SET 之前登记恢复义务；响应丢失也不能遗漏可能已经提交的全局设置。
    restore_required=true
    perform ddl-enable timeout --foreground --kill-after=5s 30s mysql --connect-timeout=5 --protocol=socket -uroot \
      -e 'SET GLOBAL log_bin_trust_function_creators=1;'
    perform ddl-enabled-value timeout --foreground --kill-after=5s 30s mysql --connect-timeout=5 --protocol=socket -uroot \
      -NBe 'SELECT @@GLOBAL.log_bin_trust_function_creators;'
    [[ $(< "$last_output") == 1 ]] || { gate_failure ddl-enable-value 'MySQL 临时 DDL 设置未生效。'; exit 1; }
  fi
  verify_frozen
  perform "$role-upgrade" timeout --foreground --kill-after=5s 660s helm upgrade --install "fullnet-$role" "$package" \
    --namespace fullnet-production "${values[@]}" --wait --wait-for-jobs --timeout 10m
  restore_ddl
  if [[ $role == api && -f /etc/nginx/conf.d/fullnet.conf ]]; then
    perform gateway timeout --foreground --kill-after=5s 60s python3 /usr/local/lib/fullnet/Refresh-Edge.py
  fi
  completed_roles+=("$role")
done
action=applied
