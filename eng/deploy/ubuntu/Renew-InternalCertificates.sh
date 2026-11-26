#!/usr/bin/env bash
# 只续签将到期的 TLS 证书，复用原私钥与 CA；Data Protection 历史解密材料禁止自动替换。
set -Eeuo pipefail
[[ $EUID == 0 ]] || exit 2
force=${1:-}
[[ -z $force || $force == --force ]] || exit 2
umask 077
openssl x509 -checkend 2592000 -noout -in /etc/fullnet/certificates/application-ca.pem >/dev/null
openssl x509 -checkend 2592000 -noout -in /etc/mysql/fullnet-tls/ca.pem >/dev/null
temporary=$(mktemp -d /etc/fullnet/certificates/.renew-XXXXXX)
trap 'rm -rf -- "$temporary"' EXIT
for role in web object; do
  if [[ $force == --force ]] || ! openssl x509 -checkend 2592000 -noout -in "/etc/fullnet/certificates/$role.pem" >/dev/null; then
    openssl x509 -req -in "/etc/fullnet/certificates/$role.csr" \
      -CA /etc/fullnet/certificates/application-ca.pem -CAkey /etc/fullnet/secrets/application-ca.key \
      -CAserial /etc/fullnet/certificates/application-ca.srl -days 825 \
      -extfile "/etc/fullnet/certificates/$role.extensions" -out "$temporary/$role.pem"
    openssl verify -CAfile /etc/fullnet/certificates/application-ca.pem "$temporary/$role.pem"
    mv -f "$temporary/$role.pem" "/etc/fullnet/certificates/$role.pem"
    if [[ $role == web ]]; then nginx -t; systemctl reload nginx; fi
  fi
done
install -m 0644 /etc/fullnet/certificates/object.pem /var/lib/fullnet-pki/object-server.pem
if [[ $force == --force ]] || ! openssl x509 -checkend 2592000 -noout -in /etc/mysql/fullnet-tls/server-cert.pem >/dev/null; then
  openssl x509 -req -in /etc/mysql/fullnet-tls/server.csr -CA /etc/mysql/fullnet-tls/ca.pem \
    -CAkey /etc/fullnet/secrets/mysql-ca.key -CAserial /etc/mysql/fullnet-tls/ca.srl -days 825 \
    -extfile /etc/fullnet/pki/mysql-extensions.cnf -out "$temporary/mysql.pem"
  openssl verify -CAfile /etc/mysql/fullnet-tls/ca.pem "$temporary/mysql.pem"
  install -m 0640 -o root -g mysql "$temporary/mysql.pem" /etc/mysql/fullnet-tls/server-cert.next
  mv -f /etc/mysql/fullnet-tls/server-cert.next /etc/mysql/fullnet-tls/server-cert.pem
  mysql --protocol=socket -uroot -e 'ALTER INSTANCE RELOAD TLS;'
fi
# 临近到期时失败并留日志，要求按保留旧证书的专门流程轮换，绝不让历史 Key Ring 失去解密能力。
openssl x509 -checkend 2592000 -noout -in /etc/fullnet/certificates/dp.pem >/dev/null
echo 'TLS 有效期检查/必要续签完成；CA、私钥与 Data Protection 历史材料保持。'
