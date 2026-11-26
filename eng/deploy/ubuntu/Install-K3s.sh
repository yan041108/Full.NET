#!/usr/bin/env bash
# 仅首次安装编排基础；应用和数据库的更新不重装 K3s，不删除任何持久卷。
set -Eeuo pipefail
umask 077
role=${1:?primary 或 secondary}
address=${2:?本机 IPv4}
peer=${3:?另一节点 IPv4}
management=${4:?管理机 IPv4}
version=${5:?已审核的固定 K3s 版本}
[[ $EUID == 0 && ( $role == primary || $role == secondary ) ]] || exit 2
[[ $version =~ ^v[0-9]+\.[0-9]+\.[0-9]+\+k3s[0-9]+$ ]] || exit 2
for value in "$address" "$peer" "$management"; do
  python3 -c 'import ipaddress,sys; ipaddress.IPv4Address(sys.argv[1])' "$value"
done
[[ ! -e /var/lib/rancher/k3s && ! -e /etc/rancher/k3s/config.yaml ]] || { echo '已有集群状态，拒绝首次安装。'; exit 3; }
export DEBIAN_FRONTEND=noninteractive
apt-get install -y --no-install-recommends nfs-common
cp -an /etc/fstab /etc/fstab.before-fullnet
swapoff -a
# kubelet 不使用交换分区；只注释 swap 项，保留原文件供人工核对。
sed -i '/^[^#].*[[:space:]]swap[[:space:]]/s/^/# Full.NET: /' /etc/fstab
install -d -m 0700 /etc/rancher/k3s
ufw allow from "$peer" to any port 8472 proto udp
ufw allow from "$peer" to any port 10250 proto tcp
ufw allow from 10.42.0.0/16
ufw allow from 10.43.0.0/16
ufw route allow from 10.42.0.0/16
ufw route allow to 10.42.0.0/16
if [[ $role == primary ]]; then
  ufw allow from "$peer" to any port 6443 proto tcp
  ufw allow from "$management" to any port 6443 proto tcp
  openssl rand -hex 32 > /etc/rancher/k3s/token
  cat > /etc/rancher/k3s/config.yaml <<EOF
node-ip: $address
advertise-address: $address
tls-san:
  - $address
write-kubeconfig-mode: "0600"
secrets-encryption: true
token-file: /etc/rancher/k3s/token
EOF
  command=server
else
  [[ -s /etc/fullnet/secrets/k3s-join-token ]] || { echo '缺少受控注入的加入 token。'; exit 4; }
  cat > /etc/rancher/k3s/config.yaml <<EOF
server: https://$peer:6443
node-ip: $address
token-file: /etc/fullnet/secrets/k3s-join-token
EOF
  command=agent
fi
curl --fail --silent --show-error --location --max-time 120 https://get.k3s.io -o /tmp/fullnet-install-k3s.sh
INSTALL_K3S_VERSION="$version" INSTALL_K3S_EXEC="$command" sh /tmp/fullnet-install-k3s.sh
if [[ $role == primary ]]; then
  # 业务共享密钥目录的生命周期独立于 Helm Release，NFS 仅允许另一节点。
  apt-get install -y --no-install-recommends nfs-kernel-server
  install -d -m 0700 -o 1654 -g 1654 /srv/fullnet/data-protection
  install -d -m 0755 /etc/exports.d
  printf '/srv/fullnet/data-protection %s(rw,sync,root_squash,no_subtree_check) %s(rw,sync,root_squash,no_subtree_check)\n' "$address" "$peer" > /etc/exports.d/fullnet.exports
  chmod 0644 /etc/exports.d/fullnet.exports
  # 仅启用 NFSv4，避免开放动态 RPC 端口。
  install -d -m 0755 /etc/nfs.conf.d
  printf '[nfsd]\nvers3=n\nvers4=y\n' > /etc/nfs.conf.d/fullnet.conf
  chmod 0644 /etc/nfs.conf.d/fullnet.conf
  ufw allow from "$peer" to any port 2049 proto tcp
  exportfs -ra
  systemctl enable nfs-server
  systemctl restart nfs-server
  k3s kubectl label node "$(hostname)" fullnet.io/node-role=primary --overwrite
  k3s secrets-encrypt status
fi
