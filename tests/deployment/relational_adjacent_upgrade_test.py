"""核对相邻候选迁移目录和发布门禁的双边证据。"""
import json
from pathlib import Path
import runpy
import tempfile
import unittest

from relational_release_evidence_test import PROVIDERS, build_fixture, write
from relational_upgrade_plan import compare_catalogs


GATE = runpy.run_path(str(Path(__file__).resolve().parents[2] / "eng/deploy/ubuntu/Verify-RelationalRelease.py"))


class AdjacentReleaseEvidenceTests(unittest.TestCase):
    def setUp(self):
        directory = tempfile.TemporaryDirectory()
        self.addCleanup(directory.cleanup)
        self.root = Path(directory.name)
        build_fixture(self.root)
        self.summary = self.read("relational-upgrade-evidence.json")
        self.summary["schemaVersion"] = 2
        self.inputs = self.summary["inputs"]
        self.inputs.pop("old")
        self.inputs.pop("rollbackSourceCommit")
        previous = {**self.read("candidate.json"), "sourceCommit": "b" * 40, "packagingCommit": "c" * 40}
        self.inputs["previous"] = {**self.inputs["candidate"], "sourceCommit": previous["sourceCommit"],
            "packagingCommit": previous["packagingCommit"], "ociRunId": "123", "candidateReceiptSha256":
            "sha256:" + write(self.root / "previous-candidate.json", previous)}
        self.inputs["migrationPlan"] = {}
        self.upgrades = {provider: self.read(provider + ".upgrade.json") for provider in PROVIDERS}
        for provider, receipt in self.upgrades.items():
            receipt.update(inputs=self.inputs, interrupted=None, resumedScripts=0, upgradedJournalCount=receipt["oldScripts"],
                           previousJournalSha256="a" * 64, upgradedJournalSha256="a" * 64)
            self.inputs["migrationPlan"][provider] = {"previousJournalSha256": "a" * 64, "candidateJournalSha256": "a" * 64,
                                                       "pending": []}

    def read(self, name):
        return json.loads((self.root / name).read_bytes())

    def verify(self):
        for provider, receipt in self.upgrades.items():
            self.summary["receipts"][provider] = write(self.root / (provider + ".upgrade.json"), receipt)
        write(self.root / "relational-upgrade-evidence.json", self.summary)
        return GATE["verify_receipts"](self.root, False)

    def pending(self, provider):
        oracle = provider == "Oracle"
        rows = [{"script": f"Full.NET.Migrations.DbUp.Migrations.{provider}.{index}_NewRelease.sql",
                 "sha256": "B" * 64, "steps": 2 if oracle else None} for index in (801, 802)]
        self.inputs["migrationPlan"][provider].update(pending=rows, candidateJournalSha256="c" * 64)
        receipt = self.upgrades[provider]
        receipt.update(resumedScripts=2, upgradedJournalCount=receipt["oldScripts"] + 2, upgradedJournalSha256="c" * 64,
                       interrupted={"script": rows[0]["script"], "exitCode": 137, "journalCount": receipt["oldScripts"],
                                    "checkpointSha256": "B" * 64 if oracle else None, "recordedSteps": 2 if oracle else None})

    def test_no_delta_carries_previous_artifact_without_claiming_interruption(self):
        _, hashes = self.verify()
        self.assertIn("previous-candidate.json", hashes)
        self.upgrades["Oracle"]["interrupted"] = {"exitCode": 137}
        with self.assertRaisesRegex(ValueError, "release_upgrade_recovery_failed"):
            self.verify()

    def test_new_scripts_require_exact_resume_count_and_oracle_checkpoint(self):
        for provider in PROVIDERS:
            self.pending(provider)
        self.verify()
        self.upgrades["Oracle"]["interrupted"]["recordedSteps"] = 1
        with self.assertRaisesRegex(ValueError, "release_upgrade_recovery_failed"):
            self.verify()
        self.upgrades["Oracle"]["interrupted"]["recordedSteps"] = 2
        self.upgrades["PostgreSql"]["resumedScripts"] = 1
        with self.assertRaisesRegex(ValueError, "release_upgrade_recovery_failed"):
            self.verify()

    def test_wrong_previous_archive_digest_or_missing_raw_receipt_is_rejected(self):
        self.inputs["previous"]["roles"] = {key: dict(value) for key, value in self.inputs["previous"]["roles"].items()}
        self.inputs["previous"]["roles"]["api"]["archiveSha256"] = "sha256:" + "f" * 64
        with self.assertRaisesRegex(ValueError, "release_previous_candidate_binding_mismatch"):
            self.verify()
        (self.root / "previous-candidate.json").unlink()
        with self.assertRaisesRegex(ValueError, "release_receipt_missing"):
            self.verify()

    def test_changed_applied_script_is_rejected_and_only_new_scripts_are_pending(self):
        previous = {"base": {"script": "base", "sha256": "old"}}
        newer = {"earlier": {"script": "earlier", "sha256": "new"}, **previous}
        self.assertEqual([newer["earlier"]], compare_catalogs(previous, newer)["pending"])
        newer["base"] = {"script": "base", "sha256": "replacement"}
        with self.assertRaisesRegex(RuntimeError, "upgrade_previously_applied_script_changed"):
            compare_catalogs(previous, newer)


if __name__ == "__main__":
    unittest.main()
