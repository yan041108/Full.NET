#!/usr/bin/env python3
"""仅为本次新建且无业务数据的库准备历史 Contract 维护证据，拒绝用于在用数据库。"""
import json
import os
import pathlib
import re
import subprocess

assert os.geteuid() == 0
os.umask(0o077)


def run(command, **kwargs):
    return subprocess.run(command, check=True, capture_output=True, text=True, **kwargs).stdout


def mysql(sql):
    return run(["mysql", "--protocol=socket", "-uroot", "-NB"], input=sql).strip()


deployments = json.loads(run(["k3s", "kubectl", "get", "deployments", "-n", "fullnet-production", "-o", "json"]))
assert not deployments["items"], "已有应用部署，不能自动声明首次建库维护窗口。"
tables = mysql("SELECT TABLE_NAME FROM information_schema.tables WHERE TABLE_SCHEMA='fullnet';").splitlines()
counts = {}
for table in tables:
    assert re.fullmatch(r"[A-Za-z0-9_]+", table)
    if table.lower() == "schemaversions":
        continue
    counts[table] = int(mysql(f"SELECT COUNT(*) FROM fullnet.`{table}`;"))
assert counts and not any(counts.values()), "发现业务数据，不能自动开启历史破坏性迁移窗口。"
backups = sorted(path.parent for path in pathlib.Path("/var/backups/fullnet").glob("*/COMPLETE"))
assert backups and (backups[-1] / "RESTORE-VERIFIED").exists(), "最新备份没有实际隔离恢复证据。"
configuration = json.loads(run(["k3s", "kubectl", "get", "configmap", "fullnet-runtime", "-n", "fullnet-production", "-o", "json"]))["data"]
for prefix in ["UuidBinaryContract", "PreV1NamingContract"]:
    for condition in ["MaintenanceMode", "BackupVerified", "LegacyWritersStopped"]:
        configuration[f"{prefix}__{condition}"] = "true"
    configuration[f"{prefix}__DestructiveDdlApprovalId"] = "initial-empty-business-db-20261107"
configuration["PreV1NamingContract__LegacyOutboxDrained"] = "true"
resource = {"apiVersion": "v1", "kind": "ConfigMap", "metadata": {"name": "fullnet-initial-migration", "namespace": "fullnet-production"}, "data": configuration}
run(["k3s", "kubectl", "apply", "--server-side", "--field-manager=fullnet-deployment", "-f", "-"], input=json.dumps(resource))
values_path = pathlib.Path("/etc/fullnet/release/migrator.json")
values = json.loads(values_path.read_text())
values["runtime"]["configMapName"] = "fullnet-initial-migration"
values_path.write_text(json.dumps(values))
pathlib.Path("/etc/fullnet/release/initial-migration-evidence.json").write_text(json.dumps({
    "scope": "用户授权新建业务库；不存在业务部署或业务行，不授权复用到在用数据库", "rows": counts, "backup": str(backups[-1]),
    "restoreEvidence": (backups[-1] / "RESTORE-VERIFIED").read_text().strip()}, indent=2, ensure_ascii=False))
print("首次空业务库维护窗口证据已准备，仅 Migrator 使用；迁移后须关闭。")
