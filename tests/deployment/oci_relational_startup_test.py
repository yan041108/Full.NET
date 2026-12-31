"""验证 PostgreSQL 和 Oracle 的候选启动证据及测试资源边界。"""
from contextlib import redirect_stdout
import io
import json
import os
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

from oci_relational_startup import replay_executed_no_scripts, verify


NETWORK = "fullnet-candidate-startup-123"
CONTAINERS = {role: NETWORK + "-" + role for role in ("database", "redis", "migrator", "api", "worker")}


class StartupFixture:
    def __init__(self, provider, replay_success=True, empty=True):
        self.provider = provider
        self.replay_success = replay_success
        self.empty = empty
        self.operations = []

    def run(self, *arguments, timeout=60, input_text=None):
        command, *args = arguments
        if (command, args[0]) in (("network", "ls"), ("ps", "-aq")):
            return ""
        if (command, args[0]) == ("network", "create"):
            if "--internal" not in args:
                raise AssertionError("候选数据库必须与外部网络隔离")
            self.operations.append("isolated-network")
            return NETWORK
        if (command, args[0]) == ("image", "inspect"):
            return json.dumps([{"Id": "sha256:" + "a" * 64, "RepoDigests": ["image@sha256:" + "b" * 64]}])
        if command == "run":
            container = args[args.index("--name") + 1]
            if "--publish" in args or "--network" not in args:
                raise AssertionError("本地测试容器必须仅加入隔离网络")
            role = next(role for role, name in CONTAINERS.items() if name == container)
            self.operations.append("start-" + role)
            if role == "migrator":
                environment = Path(args[args.index("--env-file") + 1]).read_text()
                if "Database__Provider=" + self.provider not in environment or args[-2:] != ["--seed", "baseline"]:
                    raise AssertionError("Migrator 必须使用本轮提供程序和 Baseline")
            return container
        if command == "exec":
            query = (input_text or args[-1]).lower()
            if "grant execute" in query:
                self.operations.append("oracle-schema-permissions")
                return ""
            if "schemaversions" in query:
                return "baseline:" + "a" * 64 + "\nincrement:" + "b" * 64
            if "select count(*)" in query:
                return "0" if self.empty else "1"
            if "select 1" in query:
                return "1"
        if command == "wait":
            return "0"
        if command == "start":
            self.operations.append("replay-migrator")
            return json.dumps({"@mt": "Database migration completed with {ExecutedScriptCount} executed scripts",
                               "ExecutedScriptCount": 0 if self.replay_success else 1})
        raise AssertionError("出现了意外的测试操作")

    def probe_hosts(self, containers, network, start, shared, image, startup_order):
        if startup_order != ("worker", "api"):
            raise AssertionError("候选启动应执行 Migrator、Worker、API 顺序")
        for role in startup_order:
            start(role, *shared, image(role))
        return {role: {"live": 200, "startup": 200, "ready": 200, "gracefulStopExitCode": 0} for role in startup_order}


class RelationalCandidateStartupTests(unittest.TestCase):
    def test_replay_proof_reads_the_structured_count(self):
        event = {"@mt": "Database migration completed with {ExecutedScriptCount} executed scripts",
                 "ExecutedScriptCount": 0}
        completed = json.dumps(event)
        self.assertTrue(replay_executed_no_scripts("another log entry\n" + completed))
        self.assertFalse(replay_executed_no_scripts("Database migration completed with 0 executed scripts"))
        self.assertFalse(replay_executed_no_scripts(json.dumps({**event, "ExecutedScriptCount": False})))
        self.assertFalse(replay_executed_no_scripts(completed + "\n" + completed))

    def test_testing_startup_requires_a_real_ordered_replay_and_keeps_scope(self):
        for provider in ("PostgreSql", "Oracle"):
            with self.subTest(provider=provider), tempfile.TemporaryDirectory() as temp, patch.dict(
                    os.environ, {"HOST_ENVIRONMENT": "Testing", "GITHUB_RUN_ID": "123"}):
                root = Path(temp)
                fixture = StartupFixture(provider)
                result = verify(root, fixture.run, NETWORK, CONTAINERS, fixture.probe_hosts, provider)
                self.assertEqual(provider, result["provider"])
                self.assertEqual(2, result["migrationJournalCount"])
                self.assertTrue(result["migrationReplayVerified"])
                self.assertFalse(result["productionConfigurationVerified"])
                self.assertRegex(result["migrationJournalSha256"], r"^[0-9a-f]{64}$")
                self.assertEqual(["start-migrator", "replay-migrator", "start-worker", "start-api"], fixture.operations[-4:])
                self.assertEqual(provider == "Oracle", "oracle-schema-permissions" in fixture.operations)
                self.assertFalse((root / "host.env").exists())
                self.assertFalse((root / "database.env").exists())

    def test_refuses_nonempty_database_or_failed_replay_before_business_hosts(self):
        for empty, replay_success, error in ((False, True, "candidate_initial_database_not_empty"),
                                             (True, False, "candidate_migration_replay_mismatch")):
            with self.subTest(error=error), tempfile.TemporaryDirectory() as temp, patch.dict(
                    os.environ, {"HOST_ENVIRONMENT": "Testing", "GITHUB_RUN_ID": "123"}), redirect_stdout(io.StringIO()):
                fixture = StartupFixture("PostgreSql", replay_success, empty)
                with self.assertRaisesRegex(RuntimeError, error):
                    verify(Path(temp), fixture.run, NETWORK, CONTAINERS, fixture.probe_hosts, "PostgreSql")
                self.assertNotIn("start-worker", fixture.operations)
                self.assertNotIn("start-api", fixture.operations)

    def test_refuses_unknown_environment(self):
        with tempfile.TemporaryDirectory() as temp, patch.dict(os.environ, {"HOST_ENVIRONMENT": "Staging"}):
            fixture = StartupFixture("Oracle")
            with self.assertRaisesRegex(RuntimeError, "candidate_relational_scope_invalid"):
                verify(Path(temp), fixture.run, NETWORK, CONTAINERS, fixture.probe_hosts, "Oracle")
            self.assertEqual([], fixture.operations)


if __name__ == "__main__":
    result = unittest.main(exit=False).result
    raise SystemExit(0 if result.testsRun and result.wasSuccessful() and not result.skipped else 1)
