"""验证 SQL Server 夹具的 CPU 探测、资源归属和失败关闭。"""
import importlib.util
import io
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch

SCRIPT = Path(__file__).with_name("oci_sqlserver_startup.py")
spec = importlib.util.spec_from_file_location("sqlserver_startup", SCRIPT)
module = importlib.util.module_from_spec(spec)
spec.loader.exec_module(module)
spec = importlib.util.spec_from_file_location("candidate_startup", SCRIPT.with_name("oci_candidate_startup.py"))
startup = importlib.util.module_from_spec(spec)
spec.loader.exec_module(startup)
CONTAINERS = {role: "candidate-" + role for role in ("database", "redis", "migrator", "api", "worker")}


def accepted_test_result(result):
    return (result.testsRun > 0 and result.wasSuccessful() and not result.skipped and
            not result.expectedFailures and not result.unexpectedSuccesses)


class FakeDocker:
    def __init__(self, status):
        self.status = status
        self.commands = []

    def __call__(self, *args, **kwargs):
        self.commands.append(args)
        if args[:2] == ("image", "inspect"):
            return json.dumps([{"Id": "sha256:image", "RepoDigests": ["fixture@sha256:digest"]}])
        if args[:2] == ("run", "--rm"):
            return self.status
        if args[:2] == ("run", "-d"):
            return "container-id"
        if args[:1] == ("wait",):
            return "0"
        if args[:1] == ("exec",):
            if args[-1].startswith("if test -x"):
                return "/opt/mssql-tools18/bin/sqlcmd"
            if args[-1] == "/var/opt/mssql/data/candidate-initial.bak":
                return "a" * 64 + "  candidate-initial.bak"
            query = args[-1]
            if "SELECT COUNT(*) FROM fullnet_candidate.dbo.SchemaVersions" in query:
                return "397"
            if "SELECT COUNT(*)" in query:
                return "0"
            if "SELECT 1" in query:
                return "1"
        return ""


class SqlServerAffinityTests(unittest.TestCase):
    def test_entrypoint_rejects_empty_skipped_and_unsuccessful_results(self):
        class Scenarios(unittest.TestCase):
            def test_pass(self):
                pass

            @unittest.skip("fixture")
            def test_skip(self):
                pass

            def test_fail(self):
                self.fail("fixture")

            @unittest.expectedFailure
            def test_expected_failure(self):
                self.fail("fixture")

        for name, expected in (("test_pass", True), ("test_skip", False),
                               ("test_fail", False), ("test_expected_failure", False)):
            with self.subTest(name=name):
                result = unittest.TextTestRunner(stream=io.StringIO()).run(Scenarios(name))
                self.assertEqual(expected, accepted_test_result(result))
        result = unittest.TextTestRunner(stream=io.StringIO()).run(unittest.TestSuite())
        self.assertFalse(accepted_test_result(result))
        process = subprocess.run([sys.executable, "-O", __file__, "-k", "__fullnet_missing_test__"],
                                 capture_output=True, text=True)
        self.assertEqual(1, process.returncode)
        self.assertIn("Ran 0 tests", process.stderr)

    def test_selects_first_two_allowed_cpus_without_assuming_zero(self):
        for value, expected in (("0-31", "0,1"), ("4-7,12", "4,5"), ("2,8-10", "2,8"), ("9", "9")):
            with self.subTest(value=value):
                self.assertEqual(expected, module.select_database_cpus("Name:\tcat\nCpus_allowed_list:\t" + value))

    def test_invalid_or_ambiguous_cpu_lists_are_rejected(self):
        for value in ("", "1,,2", "2-1", "1,1", "0-2,2", "-1", "1048576", "1-999999999",
                      "1\nCpus_allowed_list:\t2"):
            with self.subTest(value=value), self.assertRaisesRegex(RuntimeError, "candidate_sqlserver_cpuset_invalid"):
                module.select_database_cpus("Cpus_allowed_list:\t" + value)

    def test_fixture_uses_probed_cpus_and_registers_probe_ownership(self):
        docker = FakeDocker("Name:\tcat\nCpus_allowed_list:\t3,7-8")
        with tempfile.TemporaryDirectory() as directory, patch.dict(os.environ, {"GITHUB_RUN_ID": "123", "HOST_ENVIRONMENT": "Testing"}):
            root = Path(directory)
            result = module.verify(root, docker, "candidate-network", CONTAINERS, lambda *args: {"tested": True})
            owned = json.loads((root / "host-owned.json").read_text())
            self.assertEqual(["candidate-database", "candidate-migrator"], owned["containers"])
            self.assertFalse((root / "host.env").exists())
        probe = next(args for args in docker.commands if args[:2] == ("run", "--rm"))
        database = next(args for args in docker.commands if args[:4] == ("run", "-d", "--name", "candidate-database"))
        self.assertIn("fullnet.candidate-startup=candidate-network", probe)
        self.assertEqual("none", probe[probe.index("--network") + 1])
        self.assertEqual("3,7", database[database.index("--cpuset-cpus") + 1])
        self.assertEqual("256", database[database.index("--pids-limit") + 1])
        self.assertEqual("3,7", result["databaseCpuSet"])
        self.assertEqual(397, result["migrationJournalCount"])

    def test_bad_probe_never_starts_database_and_keeps_cleanup_ownership(self):
        docker = FakeDocker("Cpus_allowed_list:\tbad")
        with tempfile.TemporaryDirectory() as directory, patch.dict(os.environ, {"GITHUB_RUN_ID": "123", "HOST_ENVIRONMENT": "Testing"}):
            root = Path(directory)
            with self.assertRaisesRegex(RuntimeError, "candidate_sqlserver_cpuset_invalid"):
                module.verify(root, docker, "candidate-network", CONTAINERS, lambda *args: None)
            owned = json.loads((root / "host-owned.json").read_text())
            self.assertEqual(["candidate-database"], owned["containers"])
            self.assertIsNone(owned["network"])
            self.assertFalse((root / "database.env").exists())
        self.assertFalse(any(args[:2] == ("run", "-d") for args in docker.commands))

    def test_interrupted_probe_is_cleaned_using_its_owned_label(self):
        with tempfile.TemporaryDirectory() as directory, patch.dict(os.environ, {"GITHUB_RUN_ID": "123", "HOST_ENVIRONMENT": "Testing"}):
            network, containers = startup.names()
            root = Path(directory)
            present = [False]

            def docker(*args, **kwargs):
                if args[:2] == ("image", "inspect"):
                    return json.dumps([{"Id": "sha256:image", "RepoDigests": []}])
                if args[:2] == ("run", "--rm"):
                    present[0] = True
                    raise RuntimeError("probe_interrupted")
                if args[:2] == ("ps", "-aq"):
                    return containers["database"] if present[0] else ""
                if args[:1] == ("inspect",):
                    return json.dumps([{"Config": {"Labels": {"fullnet.candidate-startup": network}}}])
                if args[:2] == ("rm", "-f"):
                    present[0] = False
                return ""

            with self.assertRaisesRegex(RuntimeError, "probe_interrupted"):
                module.verify(root, docker, network, containers, lambda *args: None)
            with patch.object(startup, "run", docker):
                startup.clean(root)
            self.assertFalse(present[0])


if __name__ == "__main__":
    # 跳过或零发现不能作为 SQL Server 夹具的验证证据。
    result = unittest.main(exit=False).result
    sys.exit(0 if accepted_test_result(result) else 1)
