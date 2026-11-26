#!/usr/bin/env bash
# 每日刷新签名 CRL；签发失败不覆盖已有 DER 文件，避免发布空列表。
set -Eeuo pipefail
umask 077
temporary=$(mktemp -d /var/lib/fullnet-pki/.refresh-XXXXXX)
trap 'rm -rf -- "$temporary"' EXIT
openssl ca -config /etc/fullnet/pki/mysql-ca.cnf -gencrl -out "$temporary/mysql.crl.pem"
openssl crl -in "$temporary/mysql.crl.pem" -outform DER -out "$temporary/mysql.crl"
chmod 0644 "$temporary/mysql.crl" "$temporary/mysql.crl.pem"
mv -f "$temporary/mysql.crl.pem" /var/lib/fullnet-pki/mysql.crl.pem
mv -f "$temporary/mysql.crl" /var/lib/fullnet-pki/mysql.crl
