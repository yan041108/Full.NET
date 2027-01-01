#!/usr/bin/env bash
set -euo pipefail
(( $# > 0 )) || { echo "Supply the focused reporting TLS test command." >&2; exit 2; }

# 每次运行使用独立证书、只读账号和环回端口，所有资源随子命令退出清理。
umask 077
work="$(mktemp -d "${RUNNER_TEMP:-${TMPDIR:-/tmp}}/fullnet-report-tls.XXXXXXXX")"
pg=
oracle=
cleanup() {
  for owned in "$pg" "$oracle"; do
    if [[ -n "$owned" ]]; then docker rm -fv "$owned" >/dev/null 2>&1 || true; fi
  done
  rm -rf -- "$work"
}
trap cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM
pg_image='postgres:17-alpine@sha256:84962f84a57fd2e6333de040999ad81cb6497e10bbf428579955fec06c5db325'
# 使用包含 Oracle PKI 工具及其 Java 库的完整镜像生成监听器 Wallet。
oracle_image='gvenzl/oracle-free:23-full-faststart@sha256:5eaaedfdb089866ca49047e98f963d0664cbcc787f009bc422b013858ba6c41e'
password="Fn$(openssl rand -hex 12)"
admin_password="Fn$(openssl rand -hex 12)"
wallet_password="Fn3!$(openssl rand -hex 12)"
if [[ "${GITHUB_ACTIONS:-}" == true ]]; then
  printf '::add-mask::%s\n' "$password" "$admin_password" "$wallet_password"
fi
openssl req -x509 -newkey rsa:2048 -nodes -days 1 -keyout "$work/ca.key" -out "$work/ca.crt" \
  -subj '/CN=Full.NET ephemeral reporting test CA' -addext 'basicConstraints=critical,CA:TRUE,pathlen:0' \
  -addext 'keyUsage=critical,keyCertSign,cRLSign' 2>"$work/openssl.log"
openssl req -new -newkey rsa:2048 -nodes -keyout "$work/server.key" -out "$work/server.csr" \
  -subj '/CN=localhost' 2>>"$work/openssl.log"
cat > "$work/server.ext" <<'EOF'
basicConstraints=critical,CA:FALSE
keyUsage=critical,digitalSignature,keyEncipherment
extendedKeyUsage=serverAuth
subjectAltName=DNS:localhost,IP:127.0.0.1
EOF
openssl x509 -req -in "$work/server.csr" -extfile "$work/server.ext" -CA "$work/ca.crt" -CAkey "$work/ca.key" \
  -days 1 -out "$work/server.crt" 2>>"$work/openssl.log"
openssl pkcs12 -export -in "$work/server.crt" -inkey "$work/server.key" -certfile "$work/ca.crt" \
  -out "$work/server.p12" -passout "pass:$wallet_password"

pg="$(docker create --memory 768m --cpus 1 -p 127.0.0.1::5432 \
    -e "POSTGRES_PASSWORD=$admin_password" "$pg_image" \
    -c ssl=on -c ssl_cert_file=/tmp/server.crt -c ssl_key_file=/tmp/server.key)"
# Alpine 镜像里的 postgres 用户是 70:70。私钥的模式和所有者由 tar 直接传给容器。
tar -C "$work" --owner=70 --group=70 --mode=0600 -cf - server.key server.crt | docker cp - "$pg:/tmp"
docker start "$pg" >/dev/null
oracle="$(docker create --memory 3g --cpus 2 -p 127.0.0.1::2484 \
    -e "ORACLE_PASSWORD=$admin_password" "$oracle_image")"
docker start "$oracle" >/dev/null
docker exec "$oracle" mkdir -m 700 /tmp/report-wallet
tar -C "$work" --owner=54321 --group=54321 --mode=0600 -cf - server.p12 | docker cp - "$oracle:/tmp/report-wallet"

wait_for() {
  local seconds="$1"
  shift
  local deadline=$(( SECONDS + seconds ))
  until "$@"; do
    if (( SECONDS >= deadline )); then return 1; fi
    sleep 2
  done
}
postgres_started() { docker exec "$pg" pg_isready -U postgres -h 127.0.0.1 >/dev/null 2>&1; }
oracle_started() { docker logs "$oracle" 2>&1 | grep -F 'DATABASE IS READY TO USE' >/dev/null; }
wait_for 90 postgres_started || { echo "Reporting PostgreSQL did not start." >&2; exit 1; }
wait_for 180 oracle_started || { echo "Reporting Oracle did not start." >&2; exit 1; }
docker exec -i "$pg" psql -X -q -v ON_ERROR_STOP=1 -U postgres -d postgres -v password="$password" <<'SQL'
CREATE ROLE fullnet_report LOGIN PASSWORD :'password';
ALTER ROLE fullnet_report SET default_transaction_read_only = on;
GRANT CONNECT ON DATABASE postgres TO fullnet_report;
SQL

docker exec -i -e "REPORT_WALLET_PASSWORD=$wallet_password" -e "REPORT_READER_PASSWORD=$password" \
  "$oracle" bash -se <<'ORACLE'
orapki wallet create -wallet /tmp/report-wallet -pwd "$REPORT_WALLET_PASSWORD" >/dev/null
orapki wallet import_pkcs12 -wallet /tmp/report-wallet -pwd "$REPORT_WALLET_PASSWORD" \
  -pkcs12file /tmp/report-wallet/server.p12 -pkcs12pwd "$REPORT_WALLET_PASSWORD" >/dev/null
orapki wallet create -wallet /tmp/report-wallet -auto_login -pwd "$REPORT_WALLET_PASSWORD" >/dev/null
rm -- /tmp/report-wallet/server.p12
admin="$ORACLE_HOME/network/admin"
lsnrctl stop >/dev/null
cat > "$admin/listener.ora" <<'EOF'
LISTENER =
  (DESCRIPTION_LIST =
    (DESCRIPTION =
      (ADDRESS = (PROTOCOL = TCP)(HOST = 0.0.0.0)(PORT = 1521))
      (ADDRESS = (PROTOCOL = TCPS)(HOST = 0.0.0.0)(PORT = 2484))
    )
  )
DEFAULT_SERVICE_LISTENER = FREE
WALLET_LOCATION = (SOURCE=(METHOD=FILE)(METHOD_DATA=(DIRECTORY=/tmp/report-wallet)))
SSL_CLIENT_AUTHENTICATION = FALSE
EOF
cat >> "$admin/sqlnet.ora" <<'EOF'
WALLET_LOCATION = (SOURCE=(METHOD=FILE)(METHOD_DATA=(DIRECTORY=/tmp/report-wallet)))
SSL_CLIENT_AUTHENTICATION = FALSE
EOF
lsnrctl start >/dev/null
sqlplus -s '/ as sysdba' <<SQL
whenever oserror exit failure
whenever sqlerror exit failure
alter system register;
alter session set container=FREEPDB1;
create user fullnet_report identified by "$REPORT_READER_PASSWORD";
grant create session to fullnet_report;
exit
SQL
ORACLE

oracle_registered() { docker exec "$oracle" lsnrctl services 2>/dev/null | grep -Fi 'Service "freepdb1" has' >/dev/null; }
wait_for 60 oracle_registered || { echo "Reporting Oracle PDB did not register with its listener." >&2; exit 1; }
pg_port="$(docker port "$pg" 5432/tcp)"
oracle_port="$(docker port "$oracle" 2484/tcp)"
verify_oracle_listener() {
  timeout 5 openssl s_client -connect "$oracle_port" -CAfile "$work/ca.crt" -verify_return_error \
    -verify_hostname localhost </dev/null >"$work/oracle-tls.log" 2>&1
}
wait_for 60 verify_oracle_listener || { cat "$work/oracle-tls.log" >&2; exit 1; }

export FULLNET_TEST_REPORT_POSTGRESQL_HOST=localhost FULLNET_TEST_REPORT_POSTGRESQL_PORT="${pg_port##*:}"
export FULLNET_TEST_REPORT_POSTGRESQL_DATABASE=postgres FULLNET_TEST_REPORT_POSTGRESQL_USERNAME=fullnet_report
export FULLNET_TEST_REPORT_POSTGRESQL_PASSWORD="$password"
export FULLNET_TEST_REPORT_ORACLE_HOST=localhost FULLNET_TEST_REPORT_ORACLE_PORT="${oracle_port##*:}"
export FULLNET_TEST_REPORT_ORACLE_DATABASE=FREEPDB1 FULLNET_TEST_REPORT_ORACLE_USERNAME=fullnet_report
export FULLNET_TEST_REPORT_ORACLE_PASSWORD="$password"
# 只给子进程扩展本次的信任列表，保留操作系统原有可信根。
cat "${SSL_CERT_FILE:-/etc/ssl/certs/ca-certificates.crt}" "$work/ca.crt" > "$work/ca-bundle.crt"
export SSL_CERT_FILE="$work/ca-bundle.crt"
export PGSSLROOTCERT="$work/ca.crt"
"$@"
