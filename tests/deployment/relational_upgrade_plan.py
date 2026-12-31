"""从两个正式候选的源码对象冻结迁移目录，拒绝覆盖已发布脚本。"""
import hashlib
import re
import subprocess


PROJECT = "src/BuildingBlocks/Full.NET.Migrations.DbUp/"
PROVIDERS = ("PostgreSql", "Oracle")


def journal_digest(rows):
    return hashlib.sha256("\n".join(sorted(rows)).encode()).hexdigest()


def git(*args):
    return subprocess.check_output(["git", *args], timeout=45)


def migration_catalog(commit, provider):
    if re.fullmatch(r"[0-9a-f]{40}", commit) is None or provider not in PROVIDERS:
        raise RuntimeError("upgrade_catalog_source_invalid")
    baseline = "Baselines/" + provider + ".sql"
    increments = "Migrations/" + provider + "/"
    repairs = "BaselineRepairs/" + provider + "/"
    files = git("ls-tree", "-r", "--name-only", commit, "--", PROJECT + baseline,
                PROJECT + increments, PROJECT + repairs).decode().splitlines()
    # 修复脚本和基线与增量独立排序，保留 Migrator 的实际执行顺序。
    front = [baseline]
    if provider == "Oracle":
        front.append(repairs + "001_ConditionalUniqueness.sql")
    ordered = front + sorted(file[len(PROJECT):] for file in files if file.startswith(PROJECT + increments)) \
        + [repairs + "002_ActiveNames.sql"]
    if set(files) != {PROJECT + file for file in ordered} or len(ordered) <= len(front) + 1:
        raise RuntimeError("upgrade_catalog_resources_unexpected")
    result = {}
    for file in ordered:
        sql = git("show", commit + ":" + PROJECT + file).decode("utf-8-sig").replace("\r\n", "\n").replace("\r", "\n")
        if not sql.strip() or not re.fullmatch(r"[A-Za-z0-9_/]+\.sql", file):
            raise RuntimeError("upgrade_catalog_script_invalid")
        name = "Full.NET.Migrations.DbUp." + file.replace("/", ".")
        steps = sum(bool(item) for item in sql[sql.find("\n") + 1:].split(";\n")) if provider == "Oracle" else None
        result[name] = {"script": name, "sha256": hashlib.sha256(sql.encode()).hexdigest().upper(), "steps": steps}
    return result


def compare_catalogs(previous, candidate):
    if not previous or any(candidate.get(name) != row for name, row in previous.items()):
        raise RuntimeError("upgrade_previously_applied_script_changed")

    def journal(catalog):
        return sorted(row["script"] + ":" + row["sha256"] for row in catalog.values())

    return {"previous": journal(previous), "candidate": journal(candidate),
            "pending": [row for name, row in candidate.items() if name not in previous]}


def freeze_plan(previous, candidate):
    if previous == candidate or subprocess.run(
            ["git", "merge-base", "--is-ancestor", previous, candidate], timeout=45).returncode != 0:
        raise RuntimeError("upgrade_previous_source_not_ancestor")
    return {provider: compare_catalogs(migration_catalog(previous, provider), migration_catalog(candidate, provider))
            for provider in PROVIDERS}


def plan_evidence(plan):
    return {"previousJournalSha256": journal_digest(plan["previous"]), "candidateJournalSha256": journal_digest(plan["candidate"]),
            "pending": plan["pending"]}
