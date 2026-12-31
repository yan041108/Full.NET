#!/usr/bin/env python3
"""在本机 Linux Docker 内验证两版真实应用的存量升级、进程中断、回退和权限。"""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import secrets
import sys
import time
import urllib.error
import urllib.request
import uuid

from oci_candidate_startup import run
from oci_relational_startup import migration_script_count
from relational_upgrade_database import DATABASE, UpgradeDatabase
from relational_upgrade_plan import freeze_plan, journal_digest, plan_evidence


RUNTIME = "mcr.microsoft.com/dotnet/aspnet@sha256:529e320c926237e4e65460db697c580d8f83c0c573bb340e6846a7e8d46cb8bf"
ROLE_NAMES = ("migrator", "worker", "api")
RUNTIME_MODULES = ("Identity", "Tenancy", "Organization", "Files", "Notifications")
FIXTURE_NAMES = ("oci_relational_upgrade.py", "relational_upgrade_database.py",
                 "oci_candidate_startup.py", "oci_relational_startup.py", "relational_upgrade_plan.py")
ADMIN = "upgrade-admin"
INBOX_EVENT = "fullnet.notifications.inbox.received"
LABEL = "fullnet.relational-upgrade"
PROVIDERS = ("PostgreSql", "Oracle")
ROLLBACK_SOURCE = "207b8f68f0722b55a4c33ec1b9b1a5a252bfb3de"


def await_condition(condition, code, seconds=60):
    deadline = time.monotonic() + seconds
    while time.monotonic() < deadline:
        if condition():
            return
        time.sleep(0.5)
    raise RuntimeError(code)


def image_id(reference):
    return run("image", "inspect", "--format", "{{.Id}}", reference)


def role_path(root, role):
    return root / ("Full.NET.Host." + role.capitalize()) / "release"


def hash_inputs(root):
    roles = {}
    for role in ROLE_NAMES:
        folder = role_path(root, role)
        host = "Full.NET.Host." + role.capitalize()
        if not all((folder / (host + ext)).is_file() for ext in (".dll", ".deps.json", ".runtimeconfig.json")):
            raise RuntimeError("missing_role_build_" + role)
        digest = hashlib.sha256()
        for file in sorted(folder.rglob("*")):
            if not file.is_file():
                continue
            with file.open("rb") as stream:
                item = hashlib.file_digest(stream, "sha256").hexdigest()
            digest.update((file.relative_to(folder).as_posix() + "\0" + item + "\n").encode())
        roles[role] = digest.hexdigest()
    return roles


def hash_fixture():
    directory = Path(__file__).resolve().parent
    return {name: hashlib.sha256((directory / name).read_bytes()).hexdigest() for name in FIXTURE_NAMES}


def ci_network(run_id, provider):
    if not re.fullmatch(r"[1-9][0-9]{0,19}", run_id):
        raise RuntimeError("upgrade_ci_run_id_invalid")
    return f"fullnet-upgrade-{run_id}-{provider.lower()}"


def candidate_binding(import_receipt, candidate_file):
    """启动按正式归档核对过的不可变 Docker 镜像 ID，并冻结三角色输入。"""
    payload = candidate_file.read_bytes()
    candidate = json.loads(payload)
    imported = json.loads(import_receipt.read_text())
    if (candidate.get("scope") != "linux-jit-oci" or imported.get("scope") != "linux-oci-import"
            or not re.fullmatch(r"[1-9][0-9]{0,14}", imported.get("ociRunId", ""))
            or not all(re.fullmatch(r"[0-9a-f]{40}", imported.get(key, ""))
                       for key in ("sourceCommit", "packagingCommit", "verificationCommit"))
            or imported.get("imageImportVerified") is not True or imported.get("runtimeDiscoveryVerified") is not True
            or imported.get("candidateReceiptSha256") != "sha256:" + hashlib.sha256(payload).hexdigest()
            or any(imported.get(key) != candidate.get(key) for key in ("sourceCommit", "packagingCommit"))
            or any(set(receipt.get("roles", {})) != set(ROLE_NAMES) for receipt in (candidate, imported))):
        raise RuntimeError("upgrade_candidate_binding_invalid")
    roles = {}
    for role in ROLE_NAMES:
        binding = imported["roles"][role]
        archive = candidate["roles"][role]
        if any(not re.fullmatch(r"sha256:[0-9a-f]{64}", binding[key]) or binding[key] != archive[key]
               for key in ("archiveSha256", "manifestDigest")):
            raise RuntimeError("upgrade_candidate_digests_differ_" + role)
        digest = binding["imageId"]
        if not re.fullmatch(r"sha256:[0-9a-f]{64}", digest):
            raise RuntimeError("upgrade_candidate_image_id_invalid_" + role)
        image = json.loads(run("image", "inspect", digest))[0]
        if (image["Id"] != digest or image["RootFS"]["Layers"] != binding["rootfsDiffIds"]
                or image["Config"]["Entrypoint"] != ["dotnet", "Full.NET.Host." + role.capitalize() + ".dll"]):
            raise RuntimeError("upgrade_imported_image_changed_" + role)
        roles[role] = {key: binding[key] for key in ("imageId", "archiveSha256", "manifestDigest", "rootfsDiffIds")}
    return {**{key: imported[key] for key in ("sourceCommit", "ociRunId", "packagingCommit", "verificationCommit",
                                             "candidateReceiptSha256")}, "roles": roles}


def clean_network(network, controller=None):
    """清理本轮验收的容器、匿名卷及网络，避免接触同一执行机上的其他资源。"""
    for container in run("ps", "-aq", "--filter", "label=" + LABEL + "=" + network).splitlines():
        metadata = json.loads(run("inspect", container))[0]
        if not metadata["Name"].startswith("/" + network + "-") or metadata["Config"]["Labels"].get(LABEL) != network:
            raise RuntimeError("upgrade_owned_container_label_mismatch")
        run("rm", "-f", "-v", container)
    if run("network", "ls", "-q", "--filter", "name=^" + network + "$"):
        if run("network", "inspect", "--format", '{{ index .Labels "' + LABEL + '" }}', network) != network:
            raise RuntimeError("upgrade_owned_network_label_mismatch")
        if controller:
            run("network", "disconnect", network, controller)
        run("network", "rm", network)


class Upgrade:
    """每个提供程序拥有独立网络、数据库、运行身份和发布回执。"""

    def __init__(self, args, provider, inputs, plan=None):
        self.args = args
        self.provider = provider
        self.inputs = inputs
        self.candidate = inputs.get("candidate")
        self.previous = inputs.get("previous")
        self.plan = plan
        self.network = (ci_network(os.environ["GITHUB_RUN_ID"], provider) if self.candidate
                        else "fullnet-upgrade-" + uuid.uuid4().hex)
        self.resources = []
        self.boot_password = "Upgrade9!" + secrets.token_hex(16)
        self.redis_password = secrets.token_hex(24)
        self.passwords = {role: "Upgrade9!" + secrets.token_hex(16) for role in ("admin", "owner", "api", "worker")}
        self.db = UpgradeDatabase(run, self.network + "-db", provider, self.passwords, bool(self.candidate))
        self.client = urllib.request.build_opener(urllib.request.ProxyHandler({}))
        self.receipt = {"provider": provider, "environment": "Testing", "inputs": inputs,
                        "runtimeModules": RUNTIME_MODULES, "phases": {}}

    def start(self, name, *options):
        container = self.network + "-" + name
        self.resources.append(container)
        try:
            run("run", "-d", "--name", container, "--label", LABEL + "=" + self.network,
                "--network", self.network, *options, timeout=90)
        except RuntimeError:
            raise RuntimeError("upgrade_container_start_failed_" + name) from None
        return container

    def start_role(self, role, version, phase, *command):
        mounts = []
        if (version == "old" and not self.previous) or not self.candidate:
            root = ((self.args.daemon_old_root or self.args.old_root) if version == "old"
                    else (self.args.daemon_new_root or self.args.new_root))
            mounts = ["--mount", f"type=bind,source={role_path(root, role)},target=/app,readonly"]
        if self.candidate:
            # 相邻候选执行各自的镜像。固定历史场景仍复用当前镜像的运行时层。
            image = self.previous if version == "old" and self.previous else self.candidate
            launch = [image["roles"][role]["imageId"]]
        else:
            launch = [self.args.runtime_image, "dotnet", "Full.NET.Host." + role.capitalize() + ".dll"]
        settings = {
            "DOTNET_ENVIRONMENT": "Testing", "ASPNETCORE_ENVIRONMENT": "Testing", "ASPNETCORE_URLS": "http://+:8080",
            "Database__Provider": self.provider, "Database__ConnectionString": self.db.connection("owner" if role == "migrator" else role),
            "Identity__AllowedOrigins__0": "http://localhost", "Tenancy__HostDomains__0": "localhost",
            "Identity__AllowDevelopmentEphemeralSigningKey": "true", "Identity__RequireSecureCookies": "false",
            "Realtime__Enabled": "false", "Files__Local__RootPath": "/tmp/files",
            "DataProtection__KeyRingPath": "/tmp/keys", "CodeGeneration__Artifacts__RootDirectory": "/tmp/codegen",
            "Cache__RedisConnectionString": self.network + "-redis:6379,password=" + self.redis_password,
        }
        if role == "migrator":
            settings.update(Identity__Bootstrap__Username=ADMIN, Identity__Bootstrap__Password=self.boot_password)
        else:
            # 迁移仍应用完整清单，运行账号只验证这条业务路径所需的模块闭包。
            settings.update({f"FullNet__Modules__Enabled__{i}": module for i, module in enumerate(RUNTIME_MODULES)})
            settings.update(Notifications__Worker__Enabled="false", Files__UploadReconciliation__Enabled="false",
                            Files__ActiveReferenceClaimReconciliation__Enabled="false",
                            Files__TenantResourceReconciliation__Enabled="false")
        env = [flag for key, value in settings.items() for flag in ("-e", key + "=" + value)]
        return self.start(phase + "-" + role, "--read-only", "--tmpfs", "/tmp:rw,nosuid,nodev,mode=1777,size=128m",
                          "--tmpfs", "/tmp/codegen:rw,nosuid,nodev,uid=1654,gid=1654,mode=0700,size=16m",
                          "--memory", "768m", "--cpus", "1", "--pids-limit", "128", "--cap-drop", "ALL",
                          "--security-opt", "no-new-privileges", "--user", "1654", "--workdir", "/app",
                          *mounts, *env, *launch, *command)

    def migrate(self, version, phase, *command):
        name = self.start_role("migrator", version, phase, *command)
        if run("wait", name, timeout=300) != "0":
            raise RuntimeError("upgrade_migrator_failed_" + phase)
        count = migration_script_count(run("logs", name))
        if count is None:
            raise RuntimeError("migration_script_count_missing_" + phase)
        return count

    def address(self, container):
        return json.loads(run("inspect", container))[0]["NetworkSettings"]["Networks"][self.network]["IPAddress"]

    def request(self, host, endpoint, expected, payload=None, token=None):
        headers = {"Host": "localhost", "Origin": "http://localhost"}
        if token:
            headers["Authorization"] = "Bearer " + token
        if payload is not None:
            headers["Content-Type"] = "application/json"
        data = None if payload is None else json.dumps(payload).encode()
        request = urllib.request.Request(f"http://{host}:8080{endpoint}", data=data, headers=headers)
        try:
            with self.client.open(request, timeout=10) as response:
                if response.status != expected:
                    raise RuntimeError(f"upgrade_http_status_{endpoint}_{response.status}")
                return response.read()
        except urllib.error.HTTPError as error:
            try:
                code = json.loads(error.read(16384)).get("code", "")
                code = code if re.fullmatch(r"[a-z0-9_.-]{1,100}", str(code)) else ""
            except (ValueError, AttributeError):
                code = ""
            raise RuntimeError(f"upgrade_http_status_{endpoint}_{error.code}_{code}") from None

    def healthy(self, container):
        host = self.address(container)

        def check():
            if run("inspect", "--format", "{{.State.Running}}", container) != "true":
                raise RuntimeError("upgrade_host_exited_" + container.rsplit("-", 1)[-1])
            try:
                return all(self.request(host, "/health/" + endpoint, 200) == b"Healthy"
                           for endpoint in ("live", "startup", "ready"))
            except (OSError, RuntimeError):
                return False

        await_condition(check, "upgrade_host_not_ready_" + container.rsplit("-", 1)[-1], 95)
        return host

    def start_database(self):
        postgres = self.db.postgres
        settings = ([f"POSTGRES_DB={DATABASE}", "POSTGRES_PASSWORD=" + self.passwords["admin"]] if postgres
                    else ["ORACLE_PASSWORD=" + self.passwords["admin"]])
        env = [flag for value in settings for flag in ("-e", value)]
        ref = "postgres:17-alpine" if postgres else "gvenzl/oracle-free:23-slim-faststart"
        database_image = image_id(ref)
        self.receipt["databaseImageId"] = database_image
        self.start("db", "--memory", "1g" if postgres else "2560m", "--cpus", "2", *env, database_image)

        def ready():
            try:
                query = "SELECT 1;" if postgres else "SELECT open_mode FROM v$pdbs WHERE name='FREEPDB1';"
                return self.db.query("admin", query) == ("1" if postgres else "READ WRITE")
            except RuntimeError:
                return False

        await_condition(ready, "upgrade_database_not_ready", 180)
        self.db.prepare_accounts()
        self.start("redis", "--memory", "128m", "--cpus", "1", image_id("redis:8.6"),
                   "redis-server", "--save", "", "--appendonly", "no", "--requirepass", self.redis_password)

    def inbox(self):
        identity = "CAST(Id AS varchar(36))" if self.db.postgres else "RAWTOHEX(Id)"
        records = self.db.query("owner", f"""
SELECT {identity} || ':' || Title || ':' || Content FROM fn_notifications_inbox_message
WHERE Title IN ('upgrade-before', 'upgrade-after', 'upgrade-rollback') ORDER BY Title;
""")
        return {str(uuid.UUID(row.split(":", 1)[0])) + ":" + row.split(":", 1)[1] for row in records.splitlines()}

    def phase(self, version, phase, recipient, seen):
        worker = self.start_role("worker", version, phase)
        self.healthy(worker)
        api = self.start_role("api", version, phase)
        host = self.healthy(api)
        login = json.loads(self.request(host, "/api/v1/auth/login", 200,
                                       {"username": ADMIN, "password": self.boot_password}))
        token = login["accessToken"]
        self.request(host, "/api/v1/me", 200, token=token)
        message = json.loads(self.request(host, "/api/v1/notifications/host-inbox-messages", 201,
                                          {"recipientUserId": recipient, "title": "upgrade-" + phase,
                                           "content": "存量升级回归"}, token=token))
        identifier = str(uuid.UUID(message["id"]))
        seen.add(identifier + ":upgrade-" + phase + ":存量升级回归")
        if self.inbox() != seen:
            raise RuntimeError("existing_messages_changed_" + phase)
        count = len(seen)
        predicate = f"WHERE MessageType = '{INBOX_EVENT}'"
        def processed():
            state = self.db.query("owner", """
SELECT COUNT(*) || ':' ||
       COUNT(CASE WHEN ProcessedAtUtc IS NOT NULL AND Attempts=1 AND LockId IS NULL
                  AND LockedUntilUtc IS NULL AND DeadLetteredAtUtc IS NULL THEN 1 END) || ':' ||
       COUNT(CASE WHEN DeadLetteredAtUtc IS NOT NULL THEN 1 END)
FROM fn_outbox_message
""" + predicate + ";")
            found, completed, dead = map(int, state.split(":"))
            if found > count or dead:
                raise RuntimeError("upgrade_worker_outbox_duplicate_or_dead_" + phase)
            return found == completed == count

        await_condition(processed, "upgrade_worker_outbox_not_processed_" + phase, 45)
        if self.db.query("owner", "SELECT COUNT(*) FROM fn_outbox_message " + predicate + ";") != str(count):
            raise RuntimeError("upgrade_outbox_duplicate_" + phase)
        for container in (worker, api):
            run("stop", "--time", "20", container, timeout=30)
            if run("inspect", "--format", "{{.State.ExitCode}}:{{.State.OOMKilled}}", container) != "0:false":
                raise RuntimeError("upgrade_host_shutdown_failed")
        self.receipt["phases"][phase] = {"applicationVersion": version, "apiReady": True, "workerReady": True,
                                         "messageId": identifier, "processedOutboxEvents": count}

    def interrupt(self):
        self.db.arm_interruption()
        process = self.start_role("migrator", "new", "interrupted")
        await_condition(self.db.paused, "target_migration_did_not_reach_pause", 130)
        journal = self.db.journal()
        durable_objects = self.db.target_shape()
        progress = self.db.migration_progress()
        if (any(self.db.target in item for item in journal) or durable_objects != (0 if self.db.postgres else 1)
                or self.db.target_index_exists()):
            raise RuntimeError("target_ddl_boundary_unexpected")
        if not self.db.postgres and progress != 0:
            raise RuntimeError("oracle_target_progress_mismatch")
        run("kill", "--signal", "KILL", process)
        if run("wait", process) != "137":
            raise RuntimeError("migration_interruption_exit_mismatch")
        await_condition(lambda: not self.db.paused(), "interrupted_database_session_did_not_exit", 35)
        if self.db.journal() != journal or self.db.target_shape() != durable_objects or self.db.target_index_exists():
            raise RuntimeError("migration_state_changed_after_interruption")
        self.db.disarm_interruption()
        self.receipt["interrupted"] = {"script": self.db.target, "exitCode": 137, "journalCount": len(journal),
                                       "targetDdlPersisted": durable_objects == 1, "recordedSteps": progress}
        if self.db.columns:
            self.receipt["interrupted"]["committedColumnCount"] = durable_objects
        print(self.provider + " interrupted migration state verified", flush=True)
        return journal

    def verify(self):
        run("network", "create", "--internal", "--label", LABEL + "=" + self.network, self.network)
        if self.args.controller:
            run("network", "connect", self.network, self.args.controller)
        self.start_database()
        initial = self.migrate("old", "baseline", "--seed", "baseline")
        old_journal = self.db.journal()
        if initial < 1 or initial != len(old_journal):
            raise RuntimeError("previous_release_journal_count_mismatch")
        if self.plan is not None:
            if sorted(old_journal) != self.plan["previous"]:
                raise RuntimeError("previous_release_journal_catalog_mismatch")
        elif (any(self.db.target in entry for entry in old_journal)
              or self.db.target_shape() != 0 or self.db.target_index_exists()):
            raise RuntimeError("previous_release_has_no_pending_target_migration")
        self.receipt["previousRuntimeObjectGrants"] = self.db.grant_runtime()
        self.db.verify_runtime_boundary()
        identity = "CAST(Id AS varchar(36))" if self.db.postgres else "RAWTOHEX(Id)"
        recipient = str(uuid.UUID(self.db.query("owner", f"SELECT {identity} FROM fn_identity_user WHERE Username='{ADMIN}';")))
        seen = set()
        self.phase("old", "before", recipient, seen)
        if self.plan is not None:
            self.receipt["interrupted"] = self.interrupt_at_journal(old_journal) if self.plan["pending"] else None
            self.receipt["previousJournalSha256"] = journal_digest(old_journal)
            partial_journal, expected_partial = old_journal, True
        else:
            partial_journal = self.interrupt()
            expected_partial = (old_journal == partial_journal if self.candidate else set(old_journal) < set(partial_journal))
        if not expected_partial or self.inbox() != seen:
            raise RuntimeError("old_migration_or_business_records_changed")
        resumed_count = self.migrate("new", "resume")
        final_journal = self.db.journal()
        if self.plan is not None:
            complete = sorted(final_journal) == self.plan["candidate"] and resumed_count == len(self.plan["pending"])
        else:
            complete = (set(partial_journal) < set(final_journal) and resumed_count == len(final_journal) - len(partial_journal)
                        and (not self.candidate or resumed_count == 1) and any(self.db.target in entry for entry in final_journal)
                        and self.db.target_shape() == (len(self.db.columns) or 1) and self.db.target_index_exists())
        if not complete:
            raise RuntimeError("resumed_journal_mismatch")
        if self.migrate("new", "replay") != 0 or self.db.journal() != final_journal or self.inbox() != seen:
            raise RuntimeError("resumed_replay_or_business_data_changed")
        self.receipt["upgradedRuntimeObjectGrants"] = self.db.grant_runtime()
        self.db.verify_runtime_boundary()
        self.phase("new", "after", recipient, seen)
        self.phase("old", "rollback", recipient, seen)
        if self.db.journal() != final_journal:
            raise RuntimeError("application_rollback_modified_schema_journal")
        self.receipt.update(oldScripts=initial, resumedScripts=resumed_count, replayScripts=0,
                            upgradedJournalCount=len(final_journal), runtimeBoundaryVerified=True,
                            upgradedJournalSha256=journal_digest(final_journal))
        return self.receipt

    def interrupt_at_journal(self, journal):
        target = self.plan["pending"][0]
        script = target["script"]
        self.db.arm_journal_interruption(script)
        process = self.start_role("migrator", "new", "interrupted")
        await_condition(self.db.paused, "migration_journal_interruption_not_observed", 95)
        checkpoint = (None if self.db.postgres else f'{target["sha256"]}:{target["steps"]}')
        if self.db.journal() != journal or self.db.migration_checkpoint() != checkpoint:
            raise RuntimeError("target_journal_checkpoint_unexpected")
        run("kill", "--signal", "KILL", process)
        if run("wait", process) != "137":
            raise RuntimeError("migration_interruption_exit_mismatch")
        await_condition(lambda: not self.db.paused(), "interrupted_database_session_did_not_exit", 35)
        if self.db.journal() != journal or self.db.migration_checkpoint() != checkpoint:
            raise RuntimeError("migration_state_changed_after_interruption")
        self.db.disarm_journal_interruption()
        return {"script": script, "exitCode": 137, "journalCount": len(journal),
                "recordedSteps": target["steps"], "checkpointSha256": target["sha256"] if checkpoint else None}

    def diagnostics(self):
        for name in self.resources:
            if name.endswith("-db") or name.endswith("-redis"):
                continue
            if run("ps", "-aq", "--filter", "name=^/" + name + "$"):
                details = run("logs", "--tail", "24", name)
                for secret in (*self.passwords.values(), self.boot_password, self.redis_password):
                    details = details.replace(secret, "[redacted]")
                print(name.rsplit(self.network + "-", 1)[-1] + "\n" + details[-7000:], flush=True)

    def close(self):
        clean_network(self.network, self.args.controller)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--old-root", type=Path)
    parser.add_argument("--new-root", type=Path)
    parser.add_argument("--import-receipt", type=Path)
    parser.add_argument("--candidate-receipt", type=Path)
    parser.add_argument("--previous-import-receipt", type=Path)
    parser.add_argument("--previous-candidate-receipt", type=Path)
    parser.add_argument("--rollback-source")
    parser.add_argument("--cleanup-ci-run")
    parser.add_argument("--daemon-old-root", type=Path)
    parser.add_argument("--daemon-new-root", type=Path)
    parser.add_argument("--controller")
    parser.add_argument("--runtime-image", default=RUNTIME)
    parser.add_argument("--output", type=Path)
    parser.add_argument("--provider", action="append", choices=PROVIDERS)
    args = parser.parse_args()
    if (not sys.platform.startswith("linux") or os.environ.get("CI") != "true"
            or not Path("/var/run/docker.sock").is_socket()):
        parser.error("需要明示的 Linux 隔离执行机、本地 Docker 和专用回执目录")
    if args.cleanup_ci_run:
        for provider in PROVIDERS:
            clean_network(ci_network(args.cleanup_ci_run, provider))
        return 0
    if not args.output or not args.output.is_dir():
        parser.error("需要专用回执目录")
    plan = None
    inputs = {"fixture": hash_fixture()}
    if args.previous_import_receipt or args.previous_candidate_receipt:
        if (not all((args.previous_import_receipt, args.previous_candidate_receipt, args.import_receipt, args.candidate_receipt))
                or any((args.old_root, args.daemon_old_root, args.rollback_source, args.provider, args.new_root, args.daemon_new_root))):
            parser.error("相邻候选回归要求两组 OCI 原始回执和导入回执，分别执行两库")
        inputs["previous"] = candidate_binding(args.previous_import_receipt, args.previous_candidate_receipt)
        inputs["candidate"] = candidate_binding(args.import_receipt, args.candidate_receipt)
        if inputs["previous"]["ociRunId"] == inputs["candidate"]["ociRunId"]:
            parser.error("相邻候选需要不同的 OCI 作业")
        plan = freeze_plan(inputs["previous"]["sourceCommit"], inputs["candidate"]["sourceCommit"])
        inputs["migrationPlan"] = {provider: plan_evidence(entry) for provider, entry in plan.items()}
    elif not args.old_root:
        parser.error("需要旧版发布件")
    else:
        inputs["old"] = hash_inputs(args.old_root)
    if plan is None and (args.import_receipt or args.candidate_receipt or args.rollback_source):
        if (not args.import_receipt or not args.candidate_receipt or args.rollback_source != ROLLBACK_SOURCE
                or args.provider or args.new_root or args.daemon_new_root):
            parser.error("OCI 回归要求固定的 384 前置发布件、正式候选及两库导入回执")
        inputs["candidate"] = candidate_binding(args.import_receipt, args.candidate_receipt)
        inputs["rollbackSourceCommit"] = args.rollback_source
    elif plan is None:
        if not args.new_root:
            parser.error("需要新版发布件或已导入的正式 OCI 候选")
        inputs.update(new=hash_inputs(args.new_root), runtimeImageId=image_id(args.runtime_image))
        if any(inputs["old"][role] == inputs["new"][role] for role in ROLE_NAMES):
            parser.error("三个应用角色都需要可区分的旧版和新版构建")
    failed = False
    results = {}
    for provider in args.provider or PROVIDERS:
        hold = Upgrade(args, provider, inputs, plan[provider] if plan else None)
        receipt = None
        try:
            print(provider + " upgrade regression starting", flush=True)
            receipt = hold.verify()
            current = (candidate_binding(args.import_receipt, args.candidate_receipt) if args.import_receipt
                       else hash_inputs(args.new_root))
            previous = (candidate_binding(args.previous_import_receipt, args.previous_candidate_receipt) if plan
                        else hash_inputs(args.old_root))
            if (previous != inputs.get("previous", inputs.get("old")) or hash_fixture() != inputs["fixture"]
                    or current != inputs.get("candidate", inputs.get("new"))):
                raise RuntimeError("upgrade_role_input_changed")
        except Exception as error:
            failed = True
            receipt = None
            print(provider + ": " + str(error), flush=True)
            hold.diagnostics()
        finally:
            hold.close()
        if receipt is not None:
            results[provider] = receipt
            evidence = args.output / (provider + ".upgrade.json")
            with evidence.open("x", encoding="utf-8") as stream:
                json.dump(receipt, stream, indent=2, ensure_ascii=False)
                stream.write("\n")
            print(provider + " upgrade regression passed", flush=True)
    if not failed and args.import_receipt:
        if set(results) != set(PROVIDERS) or any(item["inputs"] != inputs for item in results.values()):
            raise RuntimeError("combined_upgrade_receipt_binding_mismatch")
        summary = {"schemaVersion": 2 if plan else 1, "status": "consistent", "providers": list(PROVIDERS), "inputs": inputs,
                   "receipts": {provider: hashlib.sha256((args.output / (provider + ".upgrade.json")).read_bytes()).hexdigest()
                                for provider in PROVIDERS}}
        if plan:
            raw = args.previous_candidate_receipt.read_bytes()
            if "sha256:" + hashlib.sha256(raw).hexdigest() != inputs["previous"]["candidateReceiptSha256"]:
                raise RuntimeError("upgrade_previous_receipt_changed")
            with (args.output / "previous-candidate.json").open("xb") as evidence:
                evidence.write(raw)
        with (args.output / "relational-upgrade-evidence.json").open("x", encoding="utf-8") as evidence:
            json.dump(summary, evidence, indent=2, sort_keys=True)
            evidence.write("\n")
    return int(failed)


if __name__ == "__main__":
    sys.exit(main())
