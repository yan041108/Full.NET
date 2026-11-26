#!/usr/bin/env bash
# 只在首次基础设施验收时使用；探针数据库与业务库隔离，不执行应用初始化。
set -Eeuo pipefail
umask 077
[[ $EUID == 0 ]] || exit 2
mode=${1:?prepare、check 或 restore}
source /etc/fullnet/infrastructure-installed
source /etc/fullnet/secrets/redis.env
export REDISCLI_AUTH=$REDIS_ADMIN_PASSWORD
if [[ $mode == prepare ]]; then
  [[ ! -e /etc/fullnet/persistence-probe ]] || { echo '探针已存在，拒绝覆盖。'; exit 3; }
  openssl rand -hex 24 > /etc/fullnet/persistence-probe
fi
marker=$(cat /etc/fullnet/persistence-probe)
[[ $marker =~ ^[0-9a-f]{48}$ ]] || exit 3
if [[ $mode == prepare ]]; then
  redis-cli --user infra-admin SET fullnet:infrastructure:persistence "$marker" | grep -qx OK
  if [[ $role == primary ]]; then
    mysql --protocol=socket -uroot <<SQL
CREATE DATABASE fullnet_infrastructure_verification;
CREATE TABLE fullnet_infrastructure_verification.fn_platform_persistenceprobe (Id INT PRIMARY KEY, Marker VARCHAR(48) NOT NULL) ENGINE=InnoDB;
INSERT INTO fullnet_infrastructure_verification.fn_platform_persistenceprobe VALUES (1,'$marker');
SQL
  fi
  echo '持久化探针已写入；未创建或播种业务库。'
elif [[ $mode == check ]]; then
  [[ $(redis-cli --user infra-admin GET fullnet:infrastructure:persistence) == "$marker" ]]
  [[ $(redis-cli --user infra-admin CONFIG GET appendonly | tail -n 1) == yes ]]
  if [[ $role == primary ]]; then
    [[ $(mysql --protocol=socket -uroot -NBe 'SELECT Marker FROM fullnet_infrastructure_verification.fn_platform_persistenceprobe WHERE Id=1;') == "$marker" ]]
    [[ $(mysql --protocol=socket -uroot -NBe 'SELECT @@require_secure_transport;') == 1 ]]
  fi
  echo '持久化与配置检查通过。'
elif [[ $mode == restore ]]; then
  # 仅为隔离恢复路径授权，不关闭 AppArmor，也不扩展在线数据目录权限。
  if [[ $role == primary && -f /etc/apparmor.d/usr.sbin.mysqld ]]; then
    if ! grep -q '\[fullnet-isolated-restore\]' /etc/apparmor.d/local/usr.sbin.mysqld; then
      cat >> /etc/apparmor.d/local/usr.sbin.mysqld <<'EOF'
# [fullnet-isolated-restore] 仅允许独立恢复验收目录，不放宽在线数据路径。
/var/tmp/fullnet-restore-*/ r,
/var/tmp/fullnet-restore-*/mysql/ r,
/var/tmp/fullnet-restore-*/mysql/** rwk,
/var/tmp/fullnet-restore-*/mysql-initialize.log rw,
EOF
      apparmor_parser -r /etc/apparmor.d/usr.sbin.mysqld
    fi
  fi
  backup=$(find /var/backups/fullnet -mindepth 2 -maxdepth 2 -name COMPLETE -printf '%h\n' | sort | tail -n 1)
  [[ -n $backup ]]
  (cd "$backup"; sha256sum -c SHA256SUMS)
  # 独立临时目录、Unix socket、禁止 TCP；绝不指向在线数据目录。
  temporary=$(mktemp -d /var/tmp/fullnet-restore-XXXXXX)
  cleanup() {
    if [[ -f $temporary/mysql/mysql.pid ]]; then
      mysqladmin --no-defaults --socket="$temporary/mysql/mysql.sock" -uroot shutdown >/dev/null 2>&1 || return 1
    fi
    if [[ -S $temporary/redis/redis.sock ]]; then
      redis-cli -s "$temporary/redis/redis.sock" SHUTDOWN NOSAVE >/dev/null || return 1
    fi
    [[ $(realpath "$temporary") == /var/tmp/fullnet-restore-* ]] || return 1
    rm -rf -- "$temporary"
  }
  trap cleanup EXIT
  install -d -m 0700 -o redis -g redis "$temporary/redis"
  chmod 0755 "$temporary"
  install -m 0600 -o redis -g redis "$backup/redis.rdb" "$temporary/redis/dump.rdb"
  runuser -u redis -- redis-server --port 0 --unixsocket "$temporary/redis/redis.sock" --unixsocketperm 700 --dir "$temporary/redis" --dbfilename dump.rdb --appendonly no --save '' --daemonize yes --pidfile "$temporary/redis/redis.pid" --logfile "$temporary/redis/restore.log"
  for attempt in {1..30}; do [[ -S $temporary/redis/redis.sock ]] && break; sleep 1; done
  unset REDISCLI_AUTH
  [[ $(redis-cli -s "$temporary/redis/redis.sock" GET fullnet:infrastructure:persistence) == "$marker" ]]
  if [[ $role == primary ]]; then
    chown mysql:mysql "$temporary"
    install -d -m 0700 -o mysql -g mysql "$temporary/mysql"
    # 初始化日志不能放进待初始化目录，否则目录非空会被 MySQL 安全检查拒绝。
    mysqld --no-defaults --initialize-insecure --user=mysql --datadir="$temporary/mysql" --log-error="$temporary/mysql-initialize.log"
    mysqld --no-defaults --user=mysql --datadir="$temporary/mysql" --socket="$temporary/mysql/mysql.sock" --pid-file="$temporary/mysql/mysql.pid" --log-error="$temporary/mysql/restore.log" --skip-networking --mysqlx=0 --daemonize
    for attempt in {1..30}; do mysqladmin --no-defaults --socket="$temporary/mysql/mysql.sock" -uroot ping >/dev/null 2>&1 && break; sleep 1; done
    gzip -dc "$backup/mysql.sql.gz" | mysql --no-defaults --socket="$temporary/mysql/mysql.sock" -uroot
    [[ $(mysql --no-defaults --socket="$temporary/mysql/mysql.sock" -uroot -NBe 'SELECT Marker FROM fullnet_infrastructure_verification.fn_platform_persistenceprobe WHERE Id=1;') == "$marker" ]]
    mysqladmin --no-defaults --socket="$temporary/mysql/mysql.sock" -uroot shutdown
  fi
  echo '隔离恢复通过：备份中的探针值与在线探针一致。'
  date -u +%FT%TZ > "$backup/RESTORE-VERIFIED"
else
  exit 2
fi
