#!/usr/bin/env bash
# 首次配置私有 CA 与带 SAN 的数据库证书；已有证书时拒绝重建，更新需独立轮换。
set -Eeuo pipefail
umask 077
address=${1:?数据库内网 IPv4}
[[ $EUID == 0 ]] || exit 2
python3 -c 'import ipaddress,sys; ipaddress.IPv4Address(sys.argv[1])' "$address"
[[ ! -e /etc/fullnet/secrets/mysql-ca.key && ! -e /etc/mysql/fullnet-tls ]] || exit 3
install -d -m 0750 -o root -g mysql /etc/mysql/fullnet-tls
openssl req -x509 -newkey rsa:3072 -nodes -days 3650 -subj /CN=FullNET-Database-CA -keyout /etc/fullnet/secrets/mysql-ca.key -out /etc/mysql/fullnet-tls/ca.pem 2>/dev/null
openssl req -newkey rsa:3072 -nodes -subj /CN=mysql.fullnet.internal -keyout /etc/mysql/fullnet-tls/server-key.pem -out /etc/mysql/fullnet-tls/server.csr 2>/dev/null
printf 'subjectAltName=DNS:mysql.fullnet.internal,DNS:%s,IP:%s\nextendedKeyUsage=serverAuth\n' "$(hostname)" "$address" > /etc/mysql/fullnet-tls/extensions.cnf
openssl x509 -req -in /etc/mysql/fullnet-tls/server.csr -CA /etc/mysql/fullnet-tls/ca.pem -CAkey /etc/fullnet/secrets/mysql-ca.key -CAcreateserial -days 825 -extfile /etc/mysql/fullnet-tls/extensions.cnf -out /etc/mysql/fullnet-tls/server-cert.pem 2>/dev/null
chown root:mysql /etc/mysql/fullnet-tls/*
chmod 0640 /etc/mysql/fullnet-tls/*
cat >> /etc/mysql/mysql.conf.d/zz-fullnet.cnf <<'EOF'
ssl-ca=/etc/mysql/fullnet-tls/ca.pem
ssl-cert=/etc/mysql/fullnet-tls/server-cert.pem
ssl-key=/etc/mysql/fullnet-tls/server-key.pem
EOF
sudo -u mysql mysqld --validate-config
systemctl restart mysql
openssl verify -CAfile /etc/mysql/fullnet-tls/ca.pem /etc/mysql/fullnet-tls/server-cert.pem
mysql --protocol=socket -uroot -NBe 'SHOW GLOBAL VARIABLES WHERE Variable_name IN ("require_secure_transport","ssl_ca","ssl_cert");'
