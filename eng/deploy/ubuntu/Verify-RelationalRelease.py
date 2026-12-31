#!/usr/bin/env python3
"""核对实际渲染的角色与正式 OCI 的两库启动、升级回执。"""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import runpy
import stat
import sys


evidence = runpy.run_path(str(Path(__file__).with_name("Verify-CandidateEvidence.py")))
require = evidence["require"]
sha = evidence["sha"]
ROLES = ("migrator", "worker", "api")
PROVIDERS = ("PostgreSql", "Oracle")
SCOPES = tuple("Production/" + provider for provider in PROVIDERS)
IDENTITY = ("sourceCommit", "packagingCommit", "ociRunId", "candidateReceiptSha256", "roles")
FILE_LIMIT = 65536


def digest(content, prefix="sha256:"):
    return prefix + hashlib.sha256(content).hexdigest()


def read_receipt(directory, name, root_owned):
    """以一次有界读取获得回执与哈希，拒绝符号链接和非普通文件。"""
    path = directory / name
    try:
        before = path.lstat()
        require(stat.S_ISREG(before.st_mode), "release_receipt_file_invalid")
        flags = os.O_RDONLY | getattr(os, "O_NOFOLLOW", 0) | getattr(os, "O_NONBLOCK", 0) | getattr(os, "O_BINARY", 0)
        with os.fdopen(os.open(path, flags), "rb") as stream:
            info = os.fstat(stream.fileno())
            require(stat.S_ISREG(info.st_mode) and os.path.samestat(before, info)
                    and info.st_nlink == 1 and 0 < info.st_size <= FILE_LIMIT, "release_receipt_file_invalid")
            require(not root_owned or info.st_uid == 0 and not info.st_mode & 0o022, "release_receipt_permissions")
            content = stream.read(FILE_LIMIT + 1)
        require(len(content) == info.st_size, "release_receipt_file_changed")
        value = evidence["parse"](content)
        require(isinstance(value, dict), "release_receipt_file_invalid")
        return value, content
    except FileNotFoundError:
        require(False, "release_receipt_missing")


def one_match(pattern, value, code):
    results = list(re.finditer(pattern, value, re.MULTILINE))
    require(len(results) == 1, code)
    return results[0]


def rendered_role(path, role):
    """读取官方 Chart 生成的 ConfigMap 与角色容器绑定，不把 values 当作实际运行配置。"""
    rendered = path.read_text(encoding="utf-8-sig")
    documents = re.split(r"(?m)^---[ \t]*$", rendered)
    maps = [doc for doc in documents if re.search(r"(?m)^kind: ConfigMap[ \t]*$", doc)
            and re.search(r"(?m)^  Database__Provider:", doc)]
    kind = "Job" if role == "migrator" else "Deployment"
    workloads = [doc for doc in documents if re.search(rf"(?m)^kind: {kind}[ \t]*$", doc)]
    require(len(maps) == len(workloads) == 1, "release_render_identity_invalid")
    config, workload = maps[0], workloads[0]
    one_match(r'^  Database__Provider:', config, "release_render_provider_invalid")
    provider = one_match(r'^  Database__Provider: "(SqlServer|MySql|PostgreSql|Oracle)"[ \t]*$',
                         config, "release_render_provider_invalid")[1]
    name = one_match(r'^metadata:[ \t]*\n  name: ([a-z0-9][a-z0-9.-]*)[ \t]*$',
                     config, "release_render_provider_invalid")[1]
    container = one_match(rf'^(?P<indent> +)containers:[ \t]*\n(?P=indent)  - name: {role}[ \t]*\n'
                          r'(?P=indent)    image: (?P<image>[^ \t\r\n]+)[ \t]*$',
                          workload, "release_render_image_invalid")
    body_lines = []
    for line in workload[container.end():].splitlines():
        if line.strip() and len(line) - len(line.lstrip(" ")) <= len(container["indent"]) + 2:
            break
        body_lines.append(line)
    body = "\n".join(body_lines)
    one_match(r'^ +- name: Database__Provider[ \t]*$', body, "release_render_provider_binding_invalid")
    binding = one_match(
        r'^(?P<indent> +)- name: Database__Provider[ \t]*$\n'
        r'(?P=indent)  valueFrom:[ \t]*\n(?P=indent)    configMapKeyRef:[ \t]*\n'
        r'(?P=indent)      name: "(?P<name>[a-z0-9][a-z0-9.-]*)"[ \t]*\n'
        r'(?P=indent)      key: Database__Provider[ \t]*$',
        body, "release_render_provider_binding_invalid")
    require(binding["name"] == name, "release_render_provider_binding_invalid")
    return provider, container["image"].strip('"'), body


def verify_adjacent_migrations(receipt, provider, migrations):
    require(isinstance(migrations, dict) and set(migrations) == {"previousJournalSha256", "candidateJournalSha256", "pending"}
            and sha(migrations["previousJournalSha256"], "") and sha(migrations["candidateJournalSha256"], ""),
            "release_upgrade_catalog_invalid")
    pending = migrations["pending"]
    oracle = provider == "Oracle"
    require(isinstance(pending, list) and all(
        isinstance(item, dict) and set(item) == {"script", "sha256", "steps"}
        and isinstance(item["script"], str) and re.fullmatch(
            rf"Full\.NET\.Migrations\.DbUp\.(?:Migrations|BaselineRepairs)\.{provider}\.[A-Za-z0-9_]+\.sql",
            item["script"])
        and isinstance(item["sha256"], str) and re.fullmatch(r"[0-9A-F]{64}", item["sha256"])
        and (type(item["steps"]) is int and item["steps"] > 0 if oracle else item["steps"] is None)
        for item in pending), "release_upgrade_catalog_invalid")
    require(len(pending) == len({item["script"] for item in pending}) and
            (migrations["previousJournalSha256"] != migrations["candidateJournalSha256"]) is bool(pending),
            "release_upgrade_catalog_invalid")
    journal = receipt["oldScripts"]
    require(receipt["resumedScripts"] == len(pending) and receipt["upgradedJournalCount"] == journal + len(pending)
            and receipt.get("previousJournalSha256") == migrations["previousJournalSha256"]
            and receipt["upgradedJournalSha256"] == migrations["candidateJournalSha256"], "release_upgrade_recovery_failed")
    interrupted = receipt.get("interrupted")
    if not pending:
        require("interrupted" in receipt and interrupted is None, "release_upgrade_recovery_failed")
        return
    first = pending[0]
    require(isinstance(interrupted, dict) and interrupted.get("script") == first["script"]
            and type(interrupted.get("exitCode")) is int and interrupted["exitCode"] == 137
            and type(interrupted.get("journalCount")) is int and interrupted["journalCount"] == journal
            and interrupted.get("checkpointSha256") == (first["sha256"] if oracle else None)
            and (type(interrupted.get("recordedSteps")) is int and interrupted["recordedSteps"] == first["steps"]
                 if oracle else interrupted.get("recordedSteps") is None), "release_upgrade_recovery_failed")


def verify_upgrade(receipt, provider, inputs, schema):
    require(receipt.get("status", "success") == "success" and receipt.get("provider") == provider
            and receipt.get("environment") == "Testing" and receipt.get("inputs") == inputs,
            "release_upgrade_scope_invalid")
    journal = receipt.get("oldScripts")
    oracle = provider == "Oracle"
    interrupted = receipt.get("interrupted")
    require(type(journal) is int and journal > 0 and type(receipt.get("resumedScripts")) is int
            and type(receipt.get("replayScripts")) is int
            and receipt["replayScripts"] == 0 and type(receipt.get("upgradedJournalCount")) is int
            and sha(receipt.get("upgradedJournalSha256"), ""), "release_upgrade_recovery_failed")
    if schema == 1:
        require(receipt["resumedScripts"] == 1 and receipt["upgradedJournalCount"] == journal + 1
                and isinstance(interrupted, dict) and interrupted.get("script") == "384_DocumentShareCreation.sql"
                and type(interrupted.get("exitCode")) is int and interrupted["exitCode"] == 137
                and type(interrupted.get("journalCount")) is int and interrupted["journalCount"] == journal
                and interrupted.get("targetDdlPersisted") is oracle
                and type(interrupted.get("committedColumnCount")) is int and interrupted["committedColumnCount"] == int(oracle)
                and (type(interrupted.get("recordedSteps")) is int and interrupted["recordedSteps"] == 0
                     if oracle else interrupted.get("recordedSteps") is None), "release_upgrade_recovery_failed")
    else:
        verify_adjacent_migrations(receipt, provider, inputs["migrationPlan"][provider])
    grants = receipt.get("upgradedRuntimeObjectGrants")
    initial_grants = receipt.get("previousRuntimeObjectGrants")
    require(receipt.get("runtimeBoundaryVerified") is True
            and receipt.get("runtimeModules") == ["Identity", "Tenancy", "Organization", "Files", "Notifications"]
            and all(isinstance(observed, dict) and set(observed) == {"api", "worker"}
                    and all(isinstance(items, list) and items and all(isinstance(item, str) for item in items)
                            for items in observed.values()) for observed in (grants, initial_grants)),
            "release_upgrade_permissions_failed")
    phases = receipt.get("phases")
    require(isinstance(phases, dict) and set(phases) == {"before", "after", "rollback"},
            "release_upgrade_rollback_failed")
    messages = set()
    for count, (phase, version) in enumerate((("before", "old"), ("after", "new"), ("rollback", "old")), 1):
        value = phases[phase]
        require(isinstance(value, dict) and value.get("applicationVersion") == version
                and value.get("apiReady") is True and value.get("workerReady") is True
                and type(value.get("processedOutboxEvents")) is int and value["processedOutboxEvents"] == count
                and isinstance(value.get("messageId"), str) and re.fullmatch(
                    r"[0-9a-f]{8}-[0-9a-f]{4}-7[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}", value["messageId"])
                and value["messageId"] not in messages, "release_upgrade_rollback_failed")
        messages.add(value["messageId"])


def verify_previous_candidate(previous, original, raw_hash, current):
    require(isinstance(previous, dict) and type(original.get("schemaVersion")) is int and original["schemaVersion"] == 1
            and original.get("scope") == "linux-jit-oci" and original.get("runtimeIdentifier") == "linux-x64"
            and original.get("imageBuildVerified") is True
            and isinstance(previous.get("ociRunId"), str) and re.fullmatch(r"[1-9][0-9]{0,14}", previous["ociRunId"])
            and previous["ociRunId"] != current["ociRunId"] and previous.get("sourceCommit") != current["sourceCommit"]
            and previous.get("candidateReceiptSha256") == raw_hash
            and all(isinstance(previous.get(key), str) and re.fullmatch(r"[0-9a-f]{40}", previous[key])
                    and previous[key] == original.get(key) for key in ("sourceCommit", "packagingCommit"))
            and isinstance(previous.get("verificationCommit"), str) and re.fullmatch(r"[0-9a-f]{40}", previous["verificationCommit"]),
            "release_previous_candidate_binding_mismatch")
    roles = previous.get("roles")
    archive_roles = original.get("roles")
    require(isinstance(roles, dict) and isinstance(archive_roles, dict) and set(roles) == set(archive_roles) == set(ROLES),
            "release_previous_candidate_binding_mismatch")
    for role in ROLES:
        binding, archive = roles[role], archive_roles[role]
        require(isinstance(binding, dict) and isinstance(archive, dict) and archive.get("status") == "packed"
                and archive.get("role") == role and sha(binding.get("imageId"), "sha256:")
                and all(sha(binding.get(key), "sha256:") and binding[key] == archive.get(key)
                        for key in ("archiveSha256", "manifestDigest"))
                and isinstance(binding.get("rootfsDiffIds"), list) and binding["rootfsDiffIds"]
                and all(sha(value, "sha256:") for value in binding["rootfsDiffIds"]),
                "release_previous_candidate_binding_mismatch")


def verify_receipts(directory, root_owned):
    require(directory is not None, "release_relational_evidence_required")
    try:
        info = directory.lstat()
    except FileNotFoundError:
        require(False, "release_receipt_missing")
    require(stat.S_ISDIR(info.st_mode) and (not root_owned or info.st_uid == 0 and not info.st_mode & 0o022),
            "release_receipt_permissions")
    hashes = {}

    def read(name):
        value, content = read_receipt(directory, name, root_owned)
        hashes[name] = digest(content)
        return value

    candidate = read("candidate.json")
    startup = [read(provider + ".verification.json") for provider in PROVIDERS]
    require(all(item.get("status", "success") == "success" for item in startup), "release_startup_failed")
    source, run_id = candidate.get("sourceCommit"), startup[0].get("ociRunId")
    require(isinstance(source, str) and isinstance(run_id, str)
            and type(candidate.get("schemaVersion")) is int and candidate["schemaVersion"] == 1
            and candidate.get("scope") == "linux-jit-oci" and candidate.get("runtimeIdentifier") == "linux-x64"
            and candidate.get("imageBuildVerified") is True, "release_candidate_invalid")
    startup_identity = evidence["verify"](startup, source, run_id, SCOPES)
    candidate_roles = candidate.get("roles")
    require(isinstance(candidate_roles, dict) and set(candidate_roles) == set(ROLES)
            and startup_identity["packagingCommit"] == candidate.get("packagingCommit")
            and startup_identity["candidateReceiptSha256"] == hashes["candidate.json"], "release_candidate_binding_mismatch")
    for role, expected in startup_identity["roles"].items():
        item = candidate_roles[role]
        require(isinstance(item, dict) and item.get("status") == "packed" and item.get("role") == role
                and all(item.get(key) == expected[key] for key in ("archiveSha256", "manifestDigest")),
                "release_candidate_digest_mismatch")

    summary = read("relational-upgrade-evidence.json")
    schema = summary.get("schemaVersion")
    require(type(schema) is int and schema in (1, 2)
            and summary.get("status") == "consistent" and summary.get("providers") == list(PROVIDERS),
            "release_upgrade_summary_failed")
    inputs = summary.get("inputs")
    require(isinstance(inputs, dict) and isinstance(inputs.get("candidate"), dict), "release_upgrade_binding_mismatch")
    upgrade_identity = inputs["candidate"]
    require(all(upgrade_identity.get(key) == startup_identity[key] for key in IDENTITY)
            and isinstance(upgrade_identity.get("verificationCommit"), str)
            and re.fullmatch(r"[0-9a-f]{40}", upgrade_identity["verificationCommit"]),
            "release_upgrade_binding_mismatch")
    if schema == 1:
        require(inputs.get("rollbackSourceCommit") == "207b8f68f0722b55a4c33ec1b9b1a5a252bfb3de"
                and isinstance(inputs.get("old"), dict) and set(inputs["old"]) == set(ROLES)
                and all(sha(value, "") for value in inputs["old"].values()), "release_rollback_artifact_invalid")
    else:
        previous = read("previous-candidate.json")
        verify_previous_candidate(inputs.get("previous"), previous, hashes["previous-candidate.json"], startup_identity)
        require(isinstance(inputs.get("migrationPlan"), dict) and set(inputs["migrationPlan"]) == set(PROVIDERS),
                "release_upgrade_catalog_invalid")
    for provider in PROVIDERS:
        name = provider + ".upgrade.json"
        verify_upgrade(read(name), provider, inputs, schema)
    require(summary.get("receipts") == {p: hashes[p + ".upgrade.json"].partition(":")[2] for p in PROVIDERS},
            "release_upgrade_receipt_digest_mismatch")
    return startup_identity, hashes


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--rendered", action="append", nargs=2, metavar=("ROLE", "FILE"), required=True)
    parser.add_argument("--tag")
    parser.add_argument("--evidence", type=Path)
    parser.add_argument("--root-owned", action="store_true")
    args = parser.parse_args()
    try:
        roles = [role for role, _ in args.rendered]
        require(len(roles) == len(set(roles)) and set(roles) <= set(ROLES), "release_render_roles_invalid")
        rendered = {role: rendered_role(Path(filename), role) for role, filename in args.rendered}
        providers = {identity[0] for identity in rendered.values()}
        require(len(providers) == 1, "release_render_provider_mismatch")
        provider = providers.pop()
        result = {"provider": provider, "evidence": None}
        if provider in PROVIDERS:
            identity, hashes = verify_receipts(args.evidence, args.root_owned)
            require(args.tag is None or args.tag == identity["sourceCommit"], "release_render_candidate_mismatch")
            for role, (_, image, _) in rendered.items():
                match = re.fullmatch(r'[a-zA-Z0-9_./:-]+@(sha256:[0-9a-f]{64})', image)
                require(match and match[1] == identity["roles"][role]["manifestDigest"],
                        "release_render_candidate_digest_mismatch")
            result["evidence"] = {"sourceCommit": identity["sourceCommit"], "ociRunId": identity["ociRunId"],
                                  "receiptSha256": hashes}
        print(json.dumps(result, sort_keys=True, separators=(",", ":")))
        return 0
    except evidence["EvidenceError"] as error:
        print(str(error), file=sys.stderr)
    except (OSError, ValueError, TypeError, KeyError, RecursionError):
        print("release_relational_evidence_invalid", file=sys.stderr)
    return 1


if __name__ == "__main__":
    sys.exit(main())
