#!/usr/bin/env bash
# 为现有私有 CA 补齐 CRL，不更换 CA/私钥；只在尚未部署业务时首次签发带 CDP 的服务证书。
set -Eeuo pipefail
[[ $EUID == 0 ]] || exit 2
primary=${1:?数据库 IPv4}
python3 -c 'import ipaddress,sys; ipaddress.IPv4Address(sys.argv[1])' "$primary"
[[ ! -e /etc/fullnet/pki/mysql-ca.cnf ]] || { echo 'PKI 已配置，使用刷新脚本。'; exit 3; }
umask 077
install -d -m 0700 /etc/fullnet/pki
install -d -m 0755 /var/lib/fullnet-pki
touch /etc/fullnet/pki/index.txt
printf '1000\n' > /etc/fullnet/pki/crlnumber
cat > /etc/fullnet/pki/mysql-ca.cnf <<'EOF'
[ca]
default_ca=fullnet
[fullnet]
database=/etc/fullnet/pki/index.txt
private_key=/etc/fullnet/secrets/mysql-ca.key
certificate=/etc/mysql/fullnet-tls/ca.pem
crlnumber=/etc/fullnet/pki/crlnumber
default_md=sha256
default_crl_days=7
EOF
cat > /etc/fullnet/pki/mysql-extensions.cnf <<EOF
subjectAltName=DNS:mysql.fullnet.internal,DNS:ubuntu-24-01,IP:$primary
extendedKeyUsage=serverAuth
crlDistributionPoints=URI:http://$primary/pki/mysql.crl
EOF
cp -an /etc/mysql/fullnet-tls/server-cert.pem /etc/mysql/fullnet-tls/server-cert.before-crl.pem
openssl x509 -req -in /etc/mysql/fullnet-tls/server.csr -CA /etc/mysql/fullnet-tls/ca.pem -CAkey /etc/fullnet/secrets/mysql-ca.key -CAcreateserial -days 825 -extfile /etc/fullnet/pki/mysql-extensions.cnf -out /etc/mysql/fullnet-tls/server-cert.pem
chown root:mysql /etc/mysql/fullnet-tls/server-cert.pem
chmod 0640 /etc/mysql/fullnet-tls/server-cert.pem
openssl ca -config /etc/fullnet/pki/mysql-ca.cnf -gencrl -out /var/lib/fullnet-pki/mysql.crl.pem
openssl crl -in /var/lib/fullnet-pki/mysql.crl.pem -outform DER -out /var/lib/fullnet-pki/mysql.crl
chmod 0644 /var/lib/fullnet-pki/*
systemctl restart mysql
openssl verify -CAfile /etc/mysql/fullnet-tls/ca.pem -CRLfile /var/lib/fullnet-pki/mysql.crl.pem -crl_check /etc/mysql/fullnet-tls/server-cert.pem
