"""用隔离发布入口检查两库的原始回执和镜像绑定。"""
import hashlib
import json
import os
from pathlib import Path
import shutil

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
        self.bundle = self.root / "relational"
        self.bundle.mkdir(mode=0o700)
        actual = os.environ.get("FULLNET_RELATIONAL_RELEASE_FIXTURE")
        if actual:
            for source in Path(actual).glob("*.json"):
                destination = self.bundle / source.name
                shutil.copyfile(source, destination)
                destination.chmod(0o600)
        else:
            build_fixture(self.bundle)
        self.original = {file.name: file.read_bytes() for file in self.bundle.glob("*.json")}

    def configure_candidate(self, provider, drift=False):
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
        self.configure(events=[])

    def assert_blocked(self, expected, role="all", argument=True):
        options = ("--relational-evidence", str(self.bundle)) if argument else ()
        mode = "--ordinary-upgrade" if role == "all" else "--plan"
        result = self.execute(role, mode, *options)
        self.assert_no_success(result)
        self.assertFalse(any(event[0] in ("mysql", "systemctl") or event[:2] == ["helm", "upgrade"]
                             for event in self.state()["events"]))
        directory = next(line.rsplit("：", 1)[1] for line in result.stderr.splitlines() if "私有诊断目录：" in line)
        self.assertEqual(expected, (Path(directory) / "relational-release-evidence.log").read_text().strip())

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
                result = self.execute("all", "--ordinary-upgrade", *options, "--expected-plan", str(expected))
                self.assertEqual(result.returncode, 0, result.stderr)
                receipt = json.loads(result.stdout)
                self.assertEqual(ROLES, tuple(receipt["completedRoles"]))
                self.assertIs(receipt["expectedPlanMatched"], True)
                self.assertEqual(provider, receipt["releaseEvidence"]["provider"])
                self.assertEqual(len(self.original), len(receipt["releaseEvidence"]["evidence"]["receiptSha256"]))
                self.assertFalse(any(event[0] == "mysql" for event in self.state()["events"]))
                single = self.execute("api", *options)
                self.assertEqual(single.returncode, 0, single.stderr)
                self.assertEqual(["api"], json.loads(single.stdout)["completedRoles"])

    def test_missing_bundle_and_individual_receipts_block_even_single_role(self):
        for provider in PROVIDERS:
            self.configure_candidate(provider)
            self.assert_blocked("release_relational_evidence_required", "api", argument=False)
            for name in ("Oracle.verification.json", "PostgreSql.upgrade.json"):
                file = self.bundle / name
                file.unlink()
                self.configure_candidate(provider)
                self.assert_blocked("release_receipt_missing")
                file.write_bytes(self.original[name])

    def test_failed_startup_and_upgrade_each_block_before_mutation(self):
        cases = (("Oracle.verification.json", {"status": "failed"}, "release_startup_failed"),
                 ("PostgreSql.upgrade.json", {"runtimeBoundaryVerified": False}, "release_upgrade_permissions_failed"),
                 ("relational-upgrade-evidence.json", {"status": "failed"}, "release_upgrade_summary_failed"))
        for name, change, expected in cases:
            with self.subTest(name=name):
                self.configure_candidate("PostgreSql")
                write(self.bundle / name, {**json.loads(self.original[name]), **change})
                self.assert_blocked(expected)
                (self.bundle / name).write_bytes(self.original[name])

    def test_render_provider_or_image_and_upgrade_digest_drift_block_before_mutation(self):
        self.configure_candidate("Oracle", drift=True)
        self.assert_blocked("release_render_candidate_digest_mismatch")
        self.configure_candidate("Oracle")
        self.configure(duplicate_provider_binding=True)
        self.assert_blocked("release_render_provider_binding_invalid")
        self.configure_candidate("Oracle")
        self.configure(duplicate_provider_binding=False)
        summary = json.loads(self.original["relational-upgrade-evidence.json"])
        summary["inputs"]["candidate"]["roles"]["api"]["manifestDigest"] = "sha256:" + "f" * 64
        write(self.bundle / "relational-upgrade-evidence.json", summary)
        self.assert_blocked("release_upgrade_binding_mismatch")

    def test_real_chart_plan_matches_relational_candidate(self):
        actual_chart = os.environ.get("FULLNET_RELATIONAL_RELEASE_CHART")
        self.chart = Path(actual_chart) if actual_chart else Path(__file__).resolve().parents[2] / "deploy/helm/fullnet"
        for provider in PROVIDERS:
            with self.subTest(provider=provider):
                self.configure_candidate(provider)
                self.configure(real_helm=True)
                result = self.execute("all", "--plan", "--relational-evidence", str(self.bundle))
                self.assertEqual(result.returncode, 0, result.stderr)
                plan = json.loads(result.stdout)
                self.assertEqual(provider, plan["releaseEvidence"]["provider"])
                self.assertEqual([], plan["completedRoles"])
                self.assertFalse(any(event[0] in ("mysql", "systemctl") or event[:2] == ["helm", "upgrade"]
                                     for event in self.state()["events"]))
