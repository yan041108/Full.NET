#!/usr/bin/env python3
"""首次业务库 Baseline 独立入口；已有账号时拒绝重新初始化或改密。"""
import copy
import json
import pathlib
import subprocess


def run(command, **kwargs):
    return subprocess.run(command, check=True, capture_output=True, text=True, **kwargs).stdout


def mysql(sql):
    return run(["mysql", "--protocol=socket", "-uroot", "-NB"], input=sql).strip()


users = int(mysql("SELECT COUNT(*) FROM fullnet.fn_identity_user;"))
if users:
    if int(mysql("SELECT COUNT(*) FROM fullnet.fn_seed_run WHERE Profile='baseline' AND Status='Succeeded';")):
        print("已有 Baseline 与用户，跳过首次播种，保留账号和密码。")
        raise SystemExit(0)
    raise SystemExit("已有用户但没有成功 Baseline 记录，停止，不能覆盖或重置。")
jobs = json.loads(run(["k3s", "kubectl", "get", "jobs", "-n", "fullnet-production", "-o", "json"]))["items"]
migration = next(job for job in jobs if job["metadata"]["name"].startswith("fullnet-migrator-") and job.get("status", {}).get("succeeded"))
specification = copy.deepcopy(migration["spec"]["template"]["spec"])
container = specification["containers"][0]
container["args"] = ["--seed", "baseline"]
container["envFrom"] = [{"configMapRef": {"name": "fullnet-runtime"}} if item.get("configMapRef", {}).get("name") == "fullnet-initial-migration" else item
                         for item in container["envFrom"]]
container["envFrom"].append({"secretRef": {"name": "fullnet-bootstrap"}})
job = {"apiVersion": "batch/v1", "kind": "Job", "metadata": {"name": "fullnet-first-baseline-20261107", "namespace": "fullnet-production"},
       "spec": {"backoffLimit": 0, "activeDeadlineSeconds": 300, "template": {"metadata": {"labels": {"app.kubernetes.io/component": "baseline"}}, "spec": specification}}}
run(["k3s", "kubectl", "create", "-f", "-"], input=json.dumps(job))
run(["k3s", "kubectl", "wait", "--for=condition=complete", "job/fullnet-first-baseline-20261107", "-n", "fullnet-production", "--timeout=300s"])
assert int(mysql("SELECT COUNT(*) FROM fullnet.fn_identity_user;")) > 0
assert int(mysql("SELECT COUNT(*) FROM fullnet.fn_seed_run WHERE Profile='baseline' AND Status='Succeeded';")) > 0
# 关闭首次迁移豁免；日常发布只引用普通配置。
values_path = pathlib.Path("/etc/fullnet/release/migrator.json")
values = json.loads(values_path.read_text())
values["runtime"]["configMapName"] = "fullnet-runtime"
values_path.write_text(json.dumps(values))
run(["k3s", "kubectl", "delete", "configmap", "fullnet-initial-migration", "-n", "fullnet-production"])
print("首次 Baseline 成功，账号未被覆盖；首次维护门禁已关闭。")
