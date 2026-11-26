#!/usr/bin/env python3
"""逐一验证真实 API 上游的网关来源、代理 HTTPS 与受保护登录；凭据和 Token 仅在内存中。"""
import http.client
from contextlib import closing
import ipaddress
import json
import os
import pathlib
import subprocess
import sys

assert os.geteuid() == 0
primary = str(ipaddress.IPv4Address(sys.argv[1]))
output = pathlib.Path(sys.argv[2])
credentials = json.loads(pathlib.Path("/etc/fullnet/secrets/administrator-login.json").read_text())
pods = json.loads(subprocess.check_output(["k3s", "kubectl", "-n", "fullnet-production", "get", "pods", "-o", "json"]))["items"]
results = []
for pod in pods:
    if pod["metadata"]["labels"].get("app.kubernetes.io/component") != "api" or pod["metadata"].get("deletionTimestamp"):
        continue
    with closing(http.client.HTTPConnection(pod["status"]["podIP"], 8080, timeout=5, source_address=(primary, 0))) as connection:
        headers = {"Host": primary, "Origin": "https://" + primary, "X-Forwarded-Proto": "https",
                   "X-Forwarded-For": primary, "Content-Type": "application/json"}
        connection.request("POST", "/api/v1/auth/login", body=json.dumps(credentials), headers=headers)
        response = connection.getresponse()
        assert response.status == 200, f"上游登录状态异常：{response.status}"
        cookies = response.headers.get_all("Set-Cookie") or []
        assert any("fullnet-refresh=" in value and "; secure" in value.lower() for value in cookies)
        token = json.loads(response.read())["accessToken"]
        headers["Authorization"] = "Bearer " + token
        connection.request("GET", "/api/v1/me", headers=headers)
        response = connection.getresponse()
        assert response.status == 200
        assert not json.loads(response.read())["passwordChangeRequired"]
        results.append({"pod": pod["metadata"]["name"], "node": pod["spec"]["nodeName"],
                        "gatewaySourceLogin": True, "secureRefreshCookie": True, "protectedMe": True})
assert len(results) == 2 and len({r["node"] for r in results}) == 2
output.parent.mkdir(parents=True, exist_ok=True)
output.write_text(json.dumps(results, ensure_ascii=False, indent=2))
print("两个跨节点 API 上游的网关来源登录、Secure Cookie 与受保护读取均通过。")
