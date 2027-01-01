#!/usr/bin/env bash
set -euo pipefail

fixture_root="$(mktemp -d "${RUNNER_TEMP:?}/fullnet-integration-fixtures.XXXXXXXX")"
environment_file="${GITHUB_ENV:?}"

case "${1:?}" in
  identity)
    printf 'FULLNET_A04_TENANT_REFRESH_REGISTRY=%s/tenant-refresh.ndjson\n' "$fixture_root" >> "$environment_file"
    exit 0
    ;;
  jit-ai|native-ai) ;;
  *) exit 2 ;;
esac

# CI 使用独立数据库容器，登记文件只记录本作业拥有的资源。
for name in \
  A04_REVOKE_DATABASE A04_EXPIRY_DATABASE A04_AUDIENCE_DATABASE A04_ORIGIN_DATABASE \
  A04_SCHEMA_DATABASE A04_INTEROP_DATABASE A04_TENANT_REPRO A04_TENANT_PERMISSION \
  A04_TENANT_RACE A04_TENANT_CURRENT_PERMISSION A04_TENANT_NATIVE_RACE \
  A04_TENANT_DISABLE_RACE A04_TENANT_ISSUE A04_TENANT_RACE_POSITIVE \
  A06_AGENT_LEASE_DATABASE A06_INTERRUPTED_BACKUP A06_BACKUP A06_CHAT_DATABASE A06_SERVICE_FAULT
do
  printf 'FULLNET_%s_REGISTRY=%s/%s.ndjson\n' "$name" "$fixture_root" "$name"
done >> "$environment_file"

# 提取经过夹具校验的官方客户端，使测试可终止真实客户端进程。
mysql_image='docker.io/library/mysql@sha256:7dcddc01f13bab2f15cde676d44d01f61fc9f99fe7785e86196dfc07d358ae2b'
mkdir "$fixture_root/mysql"
docker run --rm --network none --read-only --cap-drop ALL --platform linux/amd64 \
  --entrypoint tar "$mysql_image" -chf - -C /usr/bin mysql mysqldump \
  -C /usr/lib64 libncurses.so.6 libtinfo.so.6 | tar -xf - -C "$fixture_root/mysql"
LD_LIBRARY_PATH="$fixture_root/mysql" "$fixture_root/mysql/mysql" --version
LD_LIBRARY_PATH="$fixture_root/mysql" "$fixture_root/mysql/mysqldump" --version
printf 'FULLNET_A06_MYSQL_CLIENT_DIR=%s/mysql\n' "$fixture_root" >> "$environment_file"

if [[ "$1" == 'jit-ai' ]]; then
  parser="fullnet-jit-structured-parser:${GITHUB_RUN_ID:?}-${GITHUB_RUN_ATTEMPT:?}"
  docker build --platform linux/amd64 --tag "$parser" src/Tools/Full.NET.Ai.DocumentParser
  parser_id="$(docker image inspect --format '{{.Id}}' "$parser")"
  [[ "$parser_id" =~ ^sha256:[a-f0-9]{64}$ ]]
  mkdir "$fixture_root/structured"
  docker run --rm --pull never --network none --read-only --cap-drop ALL \
    --security-opt no-new-privileges --memory 512m --cpus 1 --pids-limit 64 \
    --tmpfs /tmp:rw,noexec,nosuid,size=16m,uid=65532,gid=65532,mode=0700 \
    --mount "type=bind,source=$PWD/tests/fixtures/ai/generate-knowledge-relations.py,target=/fixture-generator.py,readonly" \
    --entrypoint /opt/ocr/bin/python "$parser_id" -B /fixture-generator.py /tmp/fixtures --emit-base64 |
    node --input-type=module -e '
      import { createHash } from "node:crypto";
      import { readFileSync, writeFileSync } from "node:fs";
      const records = JSON.parse(readFileSync(0, "utf8"));
      if (records.length !== 1 || records[0].name !== "correction-parent-child.docx") throw new Error("结构化来源文件不匹配。");
      const { data, bytes, sha256 } = records[0];
      const content = Buffer.from(data, "base64");
      if (content.length !== bytes || createHash("sha256").update(content).digest("hex") !== sha256) throw new Error("结构化来源摘要不匹配。");
      writeFileSync(process.argv[1], content, { flag: "wx" });
    ' "$fixture_root/structured/correction-parent-child.docx"
  printf 'FULLNET_K02_PARSER_IMAGE=%s\nFULLNET_K02_STRUCTURED_FIXTURES=%s/structured\nFULLNET_K02_NODE_EXECUTABLE=%s\n' \
    "$parser_id" "$fixture_root" "$(node -p 'process.execPath')" >> "$environment_file"

  fixture_image="fullnet-document-fixture-generator:${GITHUB_RUN_ID}-${GITHUB_RUN_ATTEMPT}"
  docker build --platform linux/amd64 --build-arg "PARSER_IMAGE=$parser" --tag "$fixture_image" - <<'DOCKERFILE'
ARG PARSER_IMAGE
FROM ${PARSER_IMAGE}
USER root
RUN apt-get -o Acquire::Retries=3 update && DEBIAN_FRONTEND=noninteractive apt-get -o Acquire::Retries=3 install -y --no-install-recommends openjdk-21-jdk-headless libreoffice-writer && rm -rf /var/lib/apt/lists/*
DOCKERFILE
  mkdir "$fixture_root/document-formats"
  docker run --rm --pull never --network none --read-only --cap-drop ALL --security-opt no-new-privileges \
    --user "$(id -u):$(id -g)" --memory 2g --cpus 2 --pids-limit 128 \
    --tmpfs /tmp:rw,noexec,nosuid,size=256m,mode=1777 \
    --mount "type=bind,source=$PWD/tests/ai-parsing,target=/source,readonly" \
    --mount "type=bind,source=$fixture_root/document-formats,target=/fixtures" \
    "$fixture_image" bash /source/generate-ci-fixtures.sh /source /fixtures
  node tests/ai-parsing/run-native.mjs "$parser_id" "$fixture_root/document-formats" "$fixture_root/document-parser-results"
  printf 'FULLNET_DOCUMENT_ACCEPTANCE_MANIFEST=%s/document-parser-results/manifest.json\n' "$fixture_root" >> "$environment_file"
fi
