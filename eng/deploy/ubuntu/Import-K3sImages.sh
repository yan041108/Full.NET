#!/usr/bin/env bash
# Docker Hub 不可达时使用同版本官方离线包，禁止改用不明镜像或关闭 TLS 校验。
set -Eeuo pipefail
umask 077
version=${1:?固定 K3s 版本}
[[ $EUID == 0 && $version =~ ^v[0-9]+\.[0-9]+\.[0-9]+\+k3s[0-9]+$ ]] || exit 2
[[ $(k3s --version | head -n 1) == *" $version "* ]] || exit 3
temporary=$(mktemp -d /var/tmp/fullnet-k3s-images-XXXXXX)
trap 'rm -rf -- "$temporary"' EXIT
base="https://github.com/k3s-io/k3s/releases/download/${version/+/%2B}"
curl -fSL --retry 2 --max-time 300 "$base/sha256sum-amd64.txt" -o "$temporary/sha256sum-amd64.txt"
curl -fSL --retry 2 --max-time 600 "$base/k3s-airgap-images-amd64.tar.zst" -o "$temporary/k3s-airgap-images-amd64.tar.zst"
(cd "$temporary"; grep ' k3s-airgap-images-amd64.tar.zst$' sha256sum-amd64.txt | sha256sum -c -)
k3s ctr images import "$temporary/k3s-airgap-images-amd64.tar.zst"
echo '官方离线镜像已导入；临时下载包在退出时清理。'
