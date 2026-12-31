"""用隔离发布入口检查两库的原始回执和镜像绑定。"""
import hashlib
import json
import os
from pathlib import Path
import shutil
from datetime import datetime, timezone

from candidate_evidence_test import host, SOURCE, RUN
from ubuntu_role_release_test import _Base


PROVIDERS = ("PostgreSql", "Oracle")
ROLES = ("migrator", "worker", "api")


def write(path, value):
    path.write_text(json.dumps(value), encoding="utf-8")
    path.chmod(0o600)
    return hashlib.sha256(path.read_bytes()).hexdigest()


def build_fixture(folder):
    receipts = [host("Production", provider) for provider in PROVIDERS]
    parts = receipts[0]["roles"]
    candidate = {"schemaVersion": 1, "scope": "linux-jit-oci", "runtimeIdentifier": "linux-x64",
                 "imageBuildVerified": True, "sourceCommit": SOURCE, "packagingCommit": receipts[0]["packagingCommit"],
                 "roles": {role: {"role": role, "status": "packed", "manifestDigest": part["manifestDigest"],
                                  "archiveSha256": part["archiveSha256"]} for role, part in parts.items()}}
    candidate_sha = "sha256:" + write(folder / "candidate.json", candidate)
    for provider, value in zip(PROVIDERS, receipts):
        value["candidateReceiptSha256"] = candidate_sha
        write(folder / (provider + ".verification.json"), value)
    binding = {key: receipts[0][key] for key in ("sourceCommit", "packagingCommit", "verificationCommit")}
    binding.update(ociRunId=RUN, candidateReceiptSha256=candidate_sha, roles={
        role: {key: part[key] for key in ("archiveSha256", "manifestDigest", "imageId", "rootfsDiffIds")}
        for role, part in parts.items()})
    inputs = {"candidate": binding, "rollbackSourceCommit": "207b8f68f0722b55a4c33ec1b9b1a5a252bfb3de",
              "old": {role: "b" * 64 for role in ROLES}}
    checks = {}
    for provider in PROVIDERS:
        oracle = provider == "Oracle"
        phases = {phase: {"applicationVersion": version, "apiReady": True, "workerReady": True,
                          "messageId": f"01800000-0000-7000-8000-{count:012x}", "processedOutboxEvents": count}
                  for count, (phase, version) in enumerate((("before", "old"), ("after", "new"), ("rollback", "old")), 1)}
        grants = {"api": ["SELECT:schemaversions"], "worker": ["SELECT:schemaversions"]}
        checks[provider] = write(folder / (provider + ".upgrade.json"), {
            "provider": provider, "environment": "Testing", "inputs": inputs,
            "oldScripts": 7 + int(oracle), "resumedScripts": 1, "replayScripts": 0,
            "upgradedJournalCount": 8 + int(oracle), "upgradedJournalSha256": "b" * 64,
            "interrupted": {"script": "384_DocumentShareCreation.sql", "exitCode": 137, "journalCount": 7 + int(oracle),
                            "targetDdlPersisted": oracle, "recordedSteps": 0 if oracle else None,
                            "committedColumnCount": int(oracle)},
            "runtimeBoundaryVerified": True, "runtimeModules": ["Identity", "Tenancy", "Organization", "Files", "Notifications"],
            "previousRuntimeObjectGrants": grants, "upgradedRuntimeObjectGrants": grants, "phases": phases})
    write(folder / "relational-upgrade-evidence.json", {"schemaVersion": 1, "status": "consistent",
                                                        "inputs": inputs, "receipts": checks, "providers": list(PROVIDERS)})


class RelationalReleaseEvidenceTests(_Base):
    def setUp(self):
        super().setUp()
        self.fixture_chart = self.chart
        self.bundle = self.root / "relational"
        self.bundle.mkdir(mode=0o700)
        actual = os.environ.get("FULLNET_RELATIONAL_RELEASE_FIXTURE")
        self.original_evidence = bool(actual)
        if actual:
            for source in Path(actual).glob("*.json"):
                destination = self.bundle / source.name
                shutil.copyfile(source, destination)
                destination.chmod(0o600)
        else:
            build_fixture(self.bundle)
        self.original = {file.name: file.read_bytes() for file in self.bundle.glob("*.json")}

    def configure_candidate(self, provider, drift=False, real_helm=None):
        self.provider = provider
        if real_helm is None:
            real_helm = self.original_evidence
        chart = os.environ.get("FULLNET_RELATIONAL_RELEASE_CHART")
        self.chart = self.fixture_chart
        if real_helm:
            self.chart = Path(chart) if chart else Path(__file__).resolve().parents[2] / "deploy/helm/fullnet"
        candidate = json.loads(self.original["candidate.json"])
        digests = {role: item["manifestDigest"] for role, item in candidate["roles"].items()}
        if drift:
            digests["api"] = "sha256:" + "f" * 64
        self.common.write_text(json.dumps({
            "database": {"provider": provider},
            "image": {"tag": candidate["sourceCommit"], "digests": digests, "pullPolicy": "Never"},
            "dataProtection": {"existingClaimName": "fullnet-evidence-rwx"},
            "edgeProtection": {"declared": True, "provider": "WAF", "globalRateLimitPerSecond": 100,
                               "globalBurst": 200, "globalConcurrentConnections": 5000, "unavailablePolicy": "fail-closed",
                               "secretName": "fullnet-edge", "serviceName": "fullnet-edge"},
        }))
        self.configure(events=[], real_helm=real_helm)

    def record(self, scenario, result, roles=(), reason=None, plan=None):
        events = self.state()["events"]
        upgrades = [event[3].removeprefix("fullnet-") for event in events if event[:2] == ["helm", "upgrade"]]
        backups = sum(event[:3] == ["systemctl", "start", "fullnet-backup.service"] for event in events)
        self.assertEqual(list(roles), upgrades)
        self.assertEqual(0, backups)
        if os.environ.get("FULLNET_RELATIONAL_RELEASE_REPORT"):
            print(json.dumps({"provider": self.provider, "scenario": scenario, "exitCode": result.returncode,
                              "rejectionCode": reason, "helmUpgradeRoles": upgrades, "backupInvocations": backups,
                              "realHelmRendering": self.state()["real_helm"],
                              "releaseReceipt": json.loads(result.stdout) if not reason else None,
                              "planReceipt": plan}, sort_keys=True), flush=True)

    def assert_blocked(self, scenario, expected, role="all", argument=True):
        options = ("--relational-evidence", str(self.bundle)) if argument else ()
        mode = "--ordinary-upgrade" if role == "all" else "--plan"
        result = self.execute(role, mode, *options)
        self.assert_no_success(result)
        self.assertFalse(any(event[0] in ("mysql", "systemctl") or event[:2] == ["helm", "upgrade"]
                             for event in self.state()["events"]))
        directory = next(line.rsplit("：", 1)[1] for line in result.stderr.splitlines() if "私有诊断目录：" in line)
        rejection = (Path(directory) / "relational-release-evidence.log").read_text().strip()
        self.assertEqual(expected, rejection)
        self.record(scenario, result, reason=rejection)

    def test_valid_both_providers_reach_ordered_application_start(self):
        for provider in PROVIDERS:
            with self.subTest(provider=provider):
                self.configure_candidate(provider)
                options = ("--relational-evidence", str(self.bundle))
                plan = self.execute("all", "--plan", *options)
                self.assertEqual(plan.returncode, 0, plan.stderr)
                expected = self.root / "expected.json"
                expected.write_text(plan.stdout, encoding="utf-8")
                expected.chmod(0o600)
                target = {"cluster": "application-cluster", "database": "fullnet", "databaseId": "1234",
                          "schema": "application", "schemaId": "42"}
                backup = self.root / (provider + "-backup")
                backup.mkdir(mode=0o700)
                name = "database.dump" if provider == "PostgreSql" else "database.dmp"
                archive = backup / name
                archive.write_bytes(b"archive fixture")
                archive.chmod(0o600)
                receipt = {"schemaVersion": 1, "provider": provider, "target": target,
                           "tool": "pg_dump" if provider == "PostgreSql" else "datapump",
                           "completedAtUtc": datetime.now(timezone.utc).isoformat(),
                           "archive": {"file": name, "bytes": archive.stat().st_size,
                                       "sha256": "sha256:" + hashlib.sha256(archive.read_bytes()).hexdigest()}}
                write(backup / "backup.json", receipt)

                def expect_backup_blocked(reason, *arguments):
                    self.configure(events=[])
                    blocked = self.execute("all", "--ordinary-upgrade", *options, *arguments)
                    self.assert_no_success(blocked)
                    directory = next(line.rsplit("：", 1)[1] for line in blocked.stderr.splitlines() if "私有诊断目录：" in line)
                    self.assertEqual(reason, (Path(directory) / "relational-backup.log").read_text().strip())
                    self.assertFalse(any(event[0] in ("mysql", "systemctl") or event[:2] == ["helm", "upgrade"]
                                         for event in self.state()["events"]))

                self.configure(backup_live_target=target)
                expect_backup_blocked("relational_backup_required")
                backup_args = ("--relational-backup", str(backup))
                archive.rename(backup / "held")
                expect_backup_blocked("backup_input_missing", *backup_args)
                (backup / "held").rename(archive)
                self.configure(backup_live_target={**target, "databaseId": "another-database"})
                expect_backup_blocked("backup_target_mismatch", *backup_args)
                self.configure(backup_live_target=target)
                archive.write_bytes(b"altered archive")
                expect_backup_blocked("backup_archive_digest_mismatch", *backup_args)
                archive.write_bytes(b"archive fixture")
                self.configure(events=[])
                result = self.execute("all", "--ordinary-upgrade", *options, *backup_args, "--expected-plan", str(expected))
                self.assertEqual(result.returncode, 0, result.stderr)
                receipt = json.loads(result.stdout)
                self.assertEqual(ROLES, tuple(receipt["completedRoles"]))
                self.assertIs(receipt["expectedPlanMatched"], True)
                self.assertEqual(provider, receipt["releaseEvidence"]["provider"])
                self.assertEqual(provider, receipt["relationalBackup"]["provider"])
                self.assertEqual({name: "sha256:" + hashlib.sha256(data).hexdigest() for name, data in self.original.items()},
                                 receipt["releaseEvidence"]["evidence"]["receiptSha256"])
                self.assertFalse(any(event[0] == "mysql" for event in self.state()["events"]))
                self.record("approved-batch", result, ROLES, plan=json.loads(plan.stdout))
                self.configure(events=[])
                single = self.execute("api", *options)
                self.assertEqual(single.returncode, 0, single.stderr)
                self.assertEqual(["api"], json.loads(single.stdout)["completedRoles"])
                self.record("approved-single", single, ("api",))

    def test_missing_bundle_and_individual_receipts_block_even_single_role(self):
        files = ["Oracle.verification.json", "PostgreSql.upgrade.json"]
        if "previous-candidate.json" in self.original:
            files.append("previous-candidate.json")
        for provider in PROVIDERS:
            self.configure_candidate(provider)
            self.assert_blocked("missing-bundle", "release_relational_evidence_required", "api", argument=False)
            for name in files:
                file = self.bundle / name
                file.unlink()
                self.configure_candidate(provider)
                self.assert_blocked("missing-" + name, "release_receipt_missing")
                file.write_bytes(self.original[name])

    def test_failed_startup_and_upgrade_each_block_before_mutation(self):
        cases = (("Oracle.verification.json", {"status": "failed"}, "release_startup_failed"),
                 ("PostgreSql.upgrade.json", {"runtimeBoundaryVerified": False}, "release_upgrade_permissions_failed"),
                 ("relational-upgrade-evidence.json", {"status": "failed"}, "release_upgrade_summary_failed"))
        for provider in PROVIDERS:
            for name, change, expected in cases:
                with self.subTest(provider=provider, name=name):
                    self.configure_candidate(provider)
                    write(self.bundle / name, {**json.loads(self.original[name]), **change})
                    self.assert_blocked("failed-" + name, expected)
                    (self.bundle / name).write_bytes(self.original[name])

    def test_render_provider_or_image_and_upgrade_digest_drift_block_before_mutation(self):
        for provider in PROVIDERS:
            self.configure_candidate(provider, drift=True)
            self.assert_blocked("rendered-image-drift", "release_render_candidate_digest_mismatch")
            self.configure_candidate(provider)
            name = "relational-upgrade-evidence.json"
            summary = json.loads(self.original[name])
            summary["inputs"]["candidate"]["roles"]["api"]["manifestDigest"] = "sha256:" + "f" * 64
            write(self.bundle / name, summary)
            self.assert_blocked("receipt-image-drift", "release_upgrade_binding_mismatch")
            (self.bundle / name).write_bytes(self.original[name])
            previous = "previous-candidate.json"
            if previous in self.original:
                write(self.bundle / previous, json.loads(self.original["candidate.json"]))
                self.configure_candidate(provider)
                self.assert_blocked("previous-candidate-drift", "release_previous_candidate_binding_mismatch")
                (self.bundle / previous).write_bytes(self.original[previous])
        self.configure_candidate("Oracle", real_helm=False)
        self.configure(duplicate_provider_binding=True)
        self.assert_blocked("ambiguous-provider-binding", "release_render_provider_binding_invalid")

    def test_real_chart_plan_matches_relational_candidate(self):
        for provider in PROVIDERS:
            with self.subTest(provider=provider):
                self.configure_candidate(provider, real_helm=True)
                result = self.execute("all", "--plan", "--relational-evidence", str(self.bundle))
                self.assertEqual(result.returncode, 0, result.stderr)
                plan = json.loads(result.stdout)
                self.assertEqual(provider, plan["releaseEvidence"]["provider"])
                self.assertEqual([], plan["completedRoles"])
                self.assertFalse(any(event[0] in ("mysql", "systemctl") or event[:2] == ["helm", "upgrade"]
                                     for event in self.state()["events"]))
                self.record("approved-real-chart-plan", result)
