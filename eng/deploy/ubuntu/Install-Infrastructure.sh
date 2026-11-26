#!/usr/bin/env bash
# 首次安装独立状态服务；升级不得调用本脚本，更不得删除数据目录后重跑。
set -Eeuo pipefail
umask 077
role=${1:?primary 或 secondary}
address=${2:?本机内网 IPv4}
peer=${3:?另一节点 IPv4}
management=${4:?管理机 IPv4}
[[ $EUID == 0 && ( $role == primary || $role == secondary ) ]] || exit 2
for value in "$address" "$peer" "$management"; do
  python3 -c 'import ipaddress,sys; ipaddress.IPv4Address(sys.argv[1])' "$value"
done
[[ $(. /etc/os-release; echo "$VERSION_CODENAME") == noble ]] || exit 2
[[ ! -e /etc/fullnet/infrastructure-installed ]] || { echo '已安装：请使用升级流程，拒绝重复首次安装。'; exit 3; }
# 默认路径、服务或容器有既存状态时失败关闭，由人工核对归属与恢复点。
for path in /var/lib/mysql /var/lib/redis /etc/mysql /etc/redis; do
  [[ ! -e $path ]] || { echo "发现已有目录，停止：$path"; exit 4; }
done
if command -v docker >/dev/null || command -v mysqld >/dev/null || command -v redis-server >/dev/null; then
  echo '发现已有运行组件，先检查现有部署。'; exit 4
fi
export DEBIAN_FRONTEND=noninteractive
apt-get update -qq
apt-get install -y --no-install-recommends ca-certificates curl gnupg ufw python3 openssl rsync
install -d -m 0700 /etc/fullnet/secrets /var/backups/fullnet
install -d -m 0755 /usr/local/lib/fullnet
# 只允许管理机与另一节点访问 SSH，状态服务端口仅限明确节点。
ufw allow from "$management" to any port 22 proto tcp
ufw allow from "$peer" to any port 22 proto tcp
ufw allow from "$peer" to any port 6379 proto tcp
if [[ $role == primary ]]; then ufw allow from "$peer" to any port 3306 proto tcp; fi
ufw default deny incoming
ufw default allow outgoing
ufw --force enable
curl --fail --silent --show-error --location --max-time 60 https://packages.redis.io/gpg -o /tmp/fullnet-redis-key.asc
gpg --batch --yes --dearmor -o /usr/share/keyrings/fullnet-redis.gpg /tmp/fullnet-redis-key.asc
chmod 0644 /usr/share/keyrings/fullnet-redis.gpg
echo 'deb [signed-by=/usr/share/keyrings/fullnet-redis.gpg] https://packages.redis.io/deb noble main' > /etc/apt/sources.list.d/fullnet-redis.list
if [[ $role == primary ]]; then
  curl --fail --silent --show-error --location --max-time 60 https://repo.mysql.com/RPM-GPG-KEY-mysql-2025 -o /tmp/fullnet-mysql-key.asc
  gpg --batch --yes --dearmor -o /usr/share/keyrings/fullnet-mysql.gpg /tmp/fullnet-mysql-key.asc
  chmod 0644 /usr/share/keyrings/fullnet-mysql.gpg
  echo 'deb [signed-by=/usr/share/keyrings/fullnet-mysql.gpg] https://repo.mysql.com/apt/ubuntu noble mysql-8.4-lts' > /etc/apt/sources.list.d/fullnet-mysql.list
fi
cat > /etc/apt/preferences.d/fullnet-redis <<'EOF'
Package: redis-server redis-tools
Pin: version 6:8.6.*
Pin-Priority: 1001
EOF
apt-get update -qq
redis_version=$(apt-cache policy redis-server | awk '/Candidate:/{print $2}')
[[ $redis_version == 6:8.6.* ]] || exit 5
apt-get install -y --no-install-recommends "redis-server=$redis_version" "redis-tools=$redis_version"
systemctl stop redis-server
cp -a /etc/redis/redis.conf /etc/redis/redis.conf.vendor
python3 - "$role" "$address" <<'PY'
import pathlib,secrets,sys,os,pwd
role,address=sys.argv[1:]
app=secrets.token_hex(32); admin=secrets.token_hex(32)
secret=pathlib.Path('/etc/fullnet/secrets/redis.env')
secret.write_text(f'REDIS_APP_PASSWORD={app}\nREDIS_ADMIN_PASSWORD={admin}\n')
secret.chmod(0o600)
acl=pathlib.Path('/etc/redis/fullnet.acl')
acl.write_text(f'user default off\nuser fullnet on >{app} ~* &* +@all -@dangerous\nuser infra-admin on >{admin} ~* &* +@all\n')
uid=pwd.getpwnam('redis'); os.chown(acl,uid.pw_uid,uid.pw_gid); acl.chmod(0o600)
conf=f'''# 状态独立于应用镜像；首次安装之外禁止重建或覆盖数据。
bind 127.0.0.1 {address}
protected-mode yes
port 6379
daemonize no
supervised systemd
dir /var/lib/redis
dbfilename dump.rdb
appendonly yes
appendfsync everysec
save 900 1
save 300 10
save 60 10000
aclfile /etc/redis/fullnet.acl
maxmemory {'384mb' if role=='primary' else '256mb'}
maxmemory-policy {'allkeys-lfu' if role=='primary' else 'noeviction'}
logfile /var/log/redis/redis-server.log
'''
pathlib.Path('/etc/redis/redis.conf').write_text(conf)
PY
chown redis:redis /etc/redis/redis.conf
chmod 0640 /etc/redis/redis.conf
printf 'vm.overcommit_memory = 1\n' > /etc/sysctl.d/60-fullnet-redis.conf
sysctl -p /etc/sysctl.d/60-fullnet-redis.conf
systemctl enable --now redis-server
if [[ $role == primary ]]; then
  # 首次软件包建空实例；不创建、不播种业务库，root 使用本机 socket 认证。
  apt-get install -y --no-install-recommends mysql-community-server
  cat > /etc/mysql/mysql.conf.d/zz-fullnet.cnf <<EOF
[mysqld]
bind-address=127.0.0.1,$address
mysqlx-bind-address=127.0.0.1
server-id=1
log-bin=/var/lib/mysql/fullnet-bin
binlog-format=ROW
binlog-expire-logs-seconds=604800
sync-binlog=1
innodb-flush-log-at-trx-commit=1
innodb-buffer-pool-size=2G
max-connections=160
require-secure-transport=ON
local-infile=OFF
character-set-server=utf8mb4
collation-server=utf8mb4_0900_ai_ci
EOF
  # systemd 以 mysql 身份启动，配置无凭据且必须对该身份可读。
  chmod 0644 /etc/mysql/mysql.conf.d/zz-fullnet.cnf
  sudo -u mysql mysqld --validate-config
  systemctl enable mysql
  systemctl restart mysql
  mysql --protocol=socket -uroot -NBe 'SELECT VERSION(); SELECT @@datadir,@@log_bin,@@sync_binlog,@@innodb_flush_log_at_trx_commit,@@require_secure_transport;'
  [[ $(mysql --protocol=socket -uroot -NBe 'SELECT @@require_secure_transport;') == 1 ]] || exit 6
fi
# 固定已验收版本；安全补丁通过备份、恢复演练与受控更新推进。
apt-mark hold redis-server redis-tools
if [[ $role == primary ]]; then
  dpkg-query -W -f='${binary:Package}\n' 'mysql-community-*' 'mysql-common' 2>/dev/null | xargs -r apt-mark hold
fi
printf 'role=%s\ninstalled_utc=%s\n' "$role" "$(date -u +%FT%TZ)" > /etc/fullnet/infrastructure-installed
dpkg-query -W redis-server redis-tools
systemctl is-active redis-server
echo '基础状态服务安装完成；尚未创建业务库、初始化管理员或部署应用。'
