#!/usr/bin/env python3
"""封存或核验 PostgreSQL、Oracle 正式候选的原始发布证据。"""
import argparse
import io
import json
from pathlib import Path
import re
import runpy
import stat
import sys
import tempfile
import zipfile


release = runpy.run_path(str(Path(__file__).with_name("Verify-RelationalRelease.py")))
require, digest = release["require"], release["digest"]
read_receipt, verify_receipts = release["read_receipt"], release["verify_receipts"]
PROVIDERS, ROLES, FILE_LIMIT = release["PROVIDERS"], release["ROLES"], release["FILE_LIMIT"]
GATE = "release-gate-verification.json"
PREVIOUS = "previous-candidate.json"
SUMMARY = "relational-upgrade-evidence.json"
BASE_FILES = {GATE, SUMMARY, "candidate.json"} | {
    f"{provider}.{kind}.json" for provider in PROVIDERS for kind in ("verification", "upgrade")
}
SCENARIOS = {
    "approved-batch": None,
    "approved-single": None,
    "approved-real-chart-plan": None,
    "missing-bundle": "release_relational_evidence_required",
    "missing-Oracle.verification.json": "release_receipt_missing",
    "missing-PostgreSql.upgrade.json": "release_receipt_missing",
    "failed-Oracle.verification.json": "release_startup_failed",
    "failed-PostgreSql.upgrade.json": "release_upgrade_permissions_failed",
    "failed-relational-upgrade-evidence.json": "release_upgrade_summary_failed",
    "rendered-image-drift": "release_render_candidate_digest_mismatch",
    "receipt-image-drift": "release_upgrade_binding_mismatch",
}


def verify_gate(gate, identity, hashes, work):
    source, run_id = identity["sourceCommit"], identity["ociRunId"]
    approved = {"sourceCommit": source, "ociRunId": run_id, "receiptSha256": hashes}
    require(type(gate.get("schemaVersion")) is int and gate["schemaVersion"] == 1
            and gate.get("status") == "passed" and gate.get("scope") == "isolated-release-gate"
            and gate.get("deploymentVerified") is False and gate.get("sourceCommit") == source
            and gate.get("receiptSha256") == hashes
            and gate.get("manifestDigests") == {role: identity["roles"][role]["manifestDigest"] for role in ROLES}
            and re.fullmatch(r"[0-9a-f]{40}", gate.get("verificationCommit", ""))
            and re.fullmatch(r"[1-9][0-9]{0,14}", gate.get("verificationRunId", "")), "handoff_gate_binding_invalid")
    sources = gate["sources"]
    require(set(sources) == {"candidate", "production", "upgrade"}, "handoff_gate_sources_invalid")
    expected = {"candidate": identity["packagingCommit"],
                "upgrade": read_receipt(work, SUMMARY, False)[0]["inputs"]["candidate"]["verificationCommit"]}
    production_commits = {read_receipt(work, provider + ".verification.json", False)[0]["verificationCommit"]
                          for provider in PROVIDERS}
    for kind, item in sources.items():
        upstream = item["runId"]
        require(re.fullmatch(r"[1-9][0-9]{0,14}", upstream) and type(item["artifactId"]) is int
                and item["artifactId"] > 0 and release["sha"](item["archiveDigest"], "sha256:"),
                "handoff_gate_sources_invalid")
        if kind == "candidate":
            require(upstream == run_id and item["artifactName"] == "fullnet-linux-oci-" + source,
                    "handoff_gate_sources_invalid")
        else:
            require(upstream != run_id and item["artifactName"] == "fullnet-oci-import-" + upstream,
                    "handoff_gate_sources_invalid")
        require(({item["commit"]} == production_commits if kind == "production" else item["commit"] == expected[kind]),
                "handoff_gate_sources_invalid")

    scenarios = {(provider, name): rejection for provider in PROVIDERS for name, rejection in SCENARIOS.items()}
    scenarios["Oracle", "ambiguous-provider-binding"] = "release_render_provider_binding_invalid"
    if PREVIOUS in hashes:
        for provider in PROVIDERS:
            scenarios[provider, "missing-previous-candidate.json"] = "release_receipt_missing"
            scenarios[provider, "previous-candidate-drift"] = "release_previous_candidate_binding_mismatch"
    cases = gate["cases"]
    observed = {(item["provider"], item["scenario"]): item for item in cases}
    require(len(cases) == len(observed) and set(observed) == set(scenarios), "handoff_gate_coverage_invalid")
    for key, rejection in scenarios.items():
        case = observed[key]
        # 只有歧义绑定检查使用夹具渲染，正常计划和其余拒绝场景都运行真实 Helm。
        real_rendering = key != ("Oracle", "ambiguous-provider-binding")
        require(case["realHelmRendering"] is real_rendering and case["rejectionCode"] == rejection
                and type(case["exitCode"]) is int, "handoff_gate_case_invalid")
        if rejection:
            require(case["exitCode"] != 0 and not case["helmUpgradeRoles"] and not case["backupInvocations"],
                    "handoff_gate_case_invalid")
        else:
            observed_release = case["releaseReceipt"]["releaseEvidence"]
            require(case["exitCode"] == 0 and observed_release["provider"] == key[0]
                    and observed_release["evidence"] == approved,
                    "handoff_gate_case_invalid")


def validate(entries, run_id, source):
    # 发布入口读取同一份冻结证据。交接归档保留原字节，避免 JSON 重写改变发布门禁绑定。
    with tempfile.TemporaryDirectory(prefix="fullnet-handoff-") as folder:
        work = Path(folder)
        for name, original in entries.items():
            (work / name).write_bytes(original)
        identity, hashes = verify_receipts(work, False)
        require(identity["ociRunId"] == run_id and identity["sourceCommit"] == source, "handoff_candidate_mismatch")
        require(set(entries) == set(hashes) | {GATE}, "handoff_archive_files_invalid")
        verify_gate(read_receipt(work, GATE, False)[0], identity, hashes, work)
    return {"ociRunId": run_id, "sourceCommit": source, "receiptSha256": hashes}


def pack(evidence, gate, archive, run_id, source):
    summary = read_receipt(evidence, SUMMARY, False)[0]
    names = BASE_FILES | ({PREVIOUS} if summary.get("schemaVersion") == 2 else set())
    entries = {name: read_receipt(evidence, name, False)[1] for name in names - {GATE}}
    entries[GATE] = read_receipt(gate.parent, gate.name, False)[1]
    result = validate(entries, run_id, source)
    with zipfile.ZipFile(archive, "x") as output:
        for name in sorted(entries):
            output.writestr(name, entries[name])
    return {**result, "archiveSha256": digest(archive.read_bytes())}


def verify(archive, run_id, source, expected_digest):
    archive_limit = 9 * (FILE_LIMIT + 512)
    with archive.open("rb") as stream:
        content = stream.read(archive_limit + 1)
    require(len(content) <= archive_limit and digest(content) == expected_digest, "handoff_archive_digest_mismatch")
    with zipfile.ZipFile(io.BytesIO(content)) as bundle:
        files = bundle.infolist()
        names = {file.filename for file in files}
        require(len(files) == len(names) and names in (BASE_FILES, BASE_FILES | {PREVIOUS}) and all(
            file.compress_type == zipfile.ZIP_STORED and file.compress_size == file.file_size
            and not file.flag_bits & 1 and stat.S_IFMT(file.external_attr >> 16) in (0, stat.S_IFREG)
            and 0 < file.file_size <= FILE_LIMIT for file in files), "handoff_archive_files_invalid")
        entries = {file.filename: bundle.read(file) for file in files}
    return {**validate(entries, run_id, source), "archiveSha256": expected_digest}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest="command", required=True)
    create = commands.add_parser("pack")
    create.add_argument("--evidence", required=True, type=Path)
    create.add_argument("--gate", required=True, type=Path)
    check = commands.add_parser("verify")
    check.add_argument("--sha256", required=True)
    for command in (create, check):
        command.add_argument("--archive", required=True, type=Path)
        command.add_argument("--oci-run-id", required=True)
        command.add_argument("--source-commit", required=True)
    args = parser.parse_args()
    try:
        selected = (args.archive, args.oci_run_id, args.source_commit)
        result = pack(args.evidence, args.gate, *selected) if args.command == "pack" else verify(*selected, args.sha256)
        print(json.dumps(result, sort_keys=True, separators=(",", ":")))
        return 0
    except release["evidence"]["EvidenceError"] as error:
        print(str(error), file=sys.stderr)
    except (OSError, ValueError, TypeError, KeyError, AttributeError, RecursionError, zipfile.BadZipFile):
        print("handoff_evidence_invalid", file=sys.stderr)
    return 1


if __name__ == "__main__":
    sys.exit(main())
