"""使用发布门禁的原始输入验证归档的独立核验与失败关闭。"""
import hashlib
import json
import os
from pathlib import Path
import runpy
import shutil
import stat
import tempfile
import unittest
import zipfile


SCRIPT = Path(__file__).resolve().parents[2] / "eng/deploy/ubuntu/Relational-ReleaseHandoff.py"
handoff = runpy.run_path(str(SCRIPT))
EvidenceError = handoff["release"]["evidence"]["EvidenceError"]


def sha(path):
    return "sha256:" + hashlib.sha256(path.read_bytes()).hexdigest()


class RelationalReleaseHandoffTests(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name)
        fixture = os.environ.get("FULLNET_RELATIONAL_HANDOFF_FIXTURE")
        upstream = Path(fixture) if fixture else Path(os.environ["FULLNET_RELEASE_GATE"])
        self.gate = self.root / handoff["GATE"]
        shutil.copyfile(upstream / self.gate.name, self.gate)
        self.evidence = self.root / "receipts"
        shutil.copytree(upstream if fixture else upstream / "evidence", self.evidence)
        self.archive = self.root / "handoff.zip"
        report = json.loads(self.gate.read_bytes())
        self.run_id, self.source = report["sources"]["candidate"]["runId"], report["sourceCommit"]

    def pack(self):
        return handoff["pack"](self.evidence, self.gate, self.archive, self.run_id, self.source)

    def verify(self, archive=None, run_id=None, source=None, checksum=None):
        path = archive or self.archive
        return handoff["verify"](path, run_id or self.run_id, source or self.source, checksum or sha(path))

    def test_preserves_original_receipt_bytes_and_gate(self):
        sealed = self.pack()
        self.assertEqual(sealed, self.verify())
        self.assertEqual(sha(self.archive), sealed["archiveSha256"])
        with zipfile.ZipFile(self.archive) as archive:
            for source in self.evidence.glob("*.json"):
                if source.name != self.gate.name:
                    self.assertEqual(source.read_bytes(), archive.read(source.name))
            self.assertEqual(self.gate.read_bytes(), archive.read(self.gate.name))

    def test_rejects_other_candidate_run_commit_or_archive_digest(self):
        self.pack()
        for parameters, message in (({"run_id": "999999999999999"}, "handoff_candidate_mismatch"),
                                    ({"source": "0" * 40}, "handoff_candidate_mismatch"),
                                    ({"checksum": "sha256:" + "0" * 64}, "handoff_archive_digest_mismatch")):
            with self.subTest(parameters=parameters), self.assertRaisesRegex(EvidenceError, message):
                self.verify(**parameters)

    def test_rejects_mixed_or_missing_original_receipts_before_sealing(self):
        original = self.evidence / "Oracle.upgrade.json"
        original.write_bytes((self.evidence / "PostgreSql.upgrade.json").read_bytes())
        with self.assertRaisesRegex(EvidenceError, "release_upgrade_scope_invalid"):
            self.pack()
        self.assertFalse(self.archive.exists())
        original.unlink()
        with self.assertRaisesRegex(EvidenceError, "release_receipt_missing"):
            self.pack()
        self.assertFalse(self.archive.exists())

    def test_rejects_gate_with_changed_digest_or_missing_scenario(self):
        report = json.loads(self.gate.read_bytes())
        report["manifestDigests"]["worker"] = "sha256:" + "0" * 64
        self.gate.write_text(json.dumps(report), encoding="utf-8")
        with self.assertRaisesRegex(EvidenceError, "handoff_gate_binding_invalid"):
            self.pack()
        report["manifestDigests"]["worker"] = json.loads((self.evidence / "candidate.json").read_bytes())["roles"]["worker"]["manifestDigest"]
        report["cases"].pop()
        self.gate.write_text(json.dumps(report), encoding="utf-8")
        with self.assertRaisesRegex(EvidenceError, "handoff_gate_coverage_invalid"):
            self.pack()
        self.assertFalse(self.archive.exists())

    def test_rejects_extra_entries_and_symlinks_even_with_their_own_digest(self):
        self.pack()
        with zipfile.ZipFile(self.archive) as archive:
            originals = {name: archive.read(name) for name in archive.namelist()}
        for name in ("../extra.json", "candidate.json"):
            target = self.root / ("extra.zip" if name.startswith(".") else "symlink.zip")
            with zipfile.ZipFile(target, "x") as output:
                for original, raw in originals.items():
                    if original != name:
                        output.writestr(original, raw)
                entry = zipfile.ZipInfo(name)
                entry.create_system = 3
                entry.external_attr = (stat.S_IFLNK | 0o777) << 16
                output.writestr(entry, b"different.json")
            with self.subTest(name=name), self.assertRaisesRegex(EvidenceError, "handoff_archive_files_invalid"):
                self.verify(target)


if __name__ == "__main__":
    unittest.main()
