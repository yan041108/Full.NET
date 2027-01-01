"""在自有 Kind 集群内强制停止领取方的节点，验收 Jobs 租约跨节点恢复。"""
import argparse
import json
import os
from pathlib import Path
import subprocess
import tempfile
import time
import uuid
from datetime import datetime, timezone

from cluster_network_test import NODE_IMAGE


MYSQL = "mysql:8.0"
SQLSERVER = "mcr.microsoft.com/mssql/server:2022-CU14-ubuntu-22.04"
REDIS = "redis:8.6"
DOTNET = "mcr.microsoft.com/dotnet/aspnet@sha256:529e320c926237e4e65460db697c580d8f83c0c573bb340e6846a7e8d46cb8bf"
DEFINITION = "01940000000070008000000000000001"
EXECUTION = "01940000000070008000000000000002"
SQLCMD = ('export SQLCMDPASSWORD="$MSSQL_SA_PASSWORD"; '
          'exec /opt/mssql-tools18/bin/sqlcmd -S tcp:127.0.0.1,1433 -U sa -C -b -l 3 -h -1 -W -s "|" -d "$1"')


def eventually(probe, seconds, message):
    deadline = time.monotonic() + seconds
    while time.monotonic() < deadline:
        result = probe()
        if result:
            return result
        time.sleep(0.3)
    raise RuntimeError(message)


class Cluster:
    migration_timeout_seconds = 180

    def __init__(self, root, kind, provider):
        self.root = root
        self.kind = kind
        self.name = "fullnet-jobs-" + uuid.uuid4().hex[:10]
        self.control, self.first, self.second = (self.name + suffix for suffix in ("-control-plane", "-worker", "-worker2"))
        self.env = {**os.environ, "KUBECONFIG": str(root / "kubeconfig")}
        self.provider = provider
        self.sql_server = provider == "SqlServer"
        self.db_image = SQLSERVER if self.sql_server else MYSQL
        self.password = "Jobs9!" + uuid.uuid4().hex
        self.images = []
        self.created = False
        self.control_id = None

    def run(self, *args, timeout=120, data=None, missing=False):
        result = subprocess.run([str(arg) for arg in args], env=self.env, input=data, text=True,
                                encoding="utf-8", errors="replace", capture_output=True, timeout=timeout)
        if result.returncode and not missing:
            message = (result.stdout + "\n" + result.stderr).replace(self.password, "[redacted]").strip()
            raise RuntimeError(f"{Path(args[0]).name} {args[1]} 失败 ({result.returncode})\n{message[-3500:]}")
        return result.stdout.strip() if result.returncode == 0 else None

    def kube(self, *args, **kwargs):
        # 在本轮控制面使用和集群同版本的客户端，避免依赖宿主的默认 context。
        return self.run("docker", "exec", "-i", self.control_id, "kubectl", "--kubeconfig=/etc/kubernetes/admin.conf",
                        *args, **kwargs)

    def start(self):
        endpoint = json.loads(self.run("docker", "context", "inspect"))[0]["Endpoints"]["docker"]["Host"]
        if not endpoint.startswith(("npipe://", "unix://")) or os.environ.get("DOCKER_HOST", endpoint) not in ("", endpoint):
            raise RuntimeError("节点故障测试仅允许本地 Docker")
        if self.name in self.run(self.kind, "get", "clusters").splitlines():
            raise RuntimeError("本轮集群名称已存在")
        path = self.root / "kind.json"
        path.write_text(json.dumps({"kind": "Cluster", "apiVersion": "kind.x-k8s.io/v1alpha4",
                                    "nodes": [{"role": role} for role in ("control-plane", "worker", "worker")]}), encoding="utf-8")
        self.created = True
        self.run(self.kind, "create", "cluster", "--name", self.name, "--config", path,
                 "--image", NODE_IMAGE, "--kubeconfig", self.env["KUBECONFIG"], "--wait", "180s", timeout=300)
        self.control_id = self.owned_container(self.control)
        self.kube("wait", "--for=condition=Ready", "nodes", "--all", "--timeout=180s", timeout=200)

    def owned_container(self, name):
        container = json.loads(self.run("docker", "inspect", name))[0]
        if container["Config"]["Labels"].get("io.x-k8s.kind.cluster") != self.name:
            raise RuntimeError("节点容器不属于本轮集群")
        return container["Id"]

    def cleanup(self):
        try:
            if self.created:
                self.run(self.kind, "delete", "cluster", "--name", self.name, timeout=150)
                if self.run("docker", "ps", "-aq", "--filter", "label=io.x-k8s.kind.cluster=" + self.name):
                    raise RuntimeError("本轮节点容器未回收")
        finally:
            for image in reversed(self.images):
                self.run("docker", "image", "rm", image)

    def diagnostics(self):
        if self.control_id is None:
            return
        for args in (("get", "pods", "-o", "wide"), ("logs", "worker-a", "--tail=18"),
                     ("logs", "worker-b", "--tail=18")):
            try:
                result = self.kube(*args, timeout=8, missing=True)
            except subprocess.TimeoutExpired:
                continue
            if result:
                print(result.replace(self.password, "[redacted]"), flush=True)

    def image(self, output, role):
        image = f"{self.name}-{role}:test"
        self.run("docker", "build", "--pull=false", "--tag", image, "-f", "-", output, timeout=240,
                 data=f"FROM {DOTNET}\nWORKDIR /app\nCOPY . .\n")
        self.images.append(image)
        return image

    def load(self, image, *nodes):
        archive = self.root / "linux-amd64-image.tar"
        try:
            # Docker Desktop 缓存的多平台清单可能只包含本机平台的层，先导出 Kind 实际运行的平台。
            self.run("docker", "image", "save", "--platform", "linux/amd64", "--output", archive, image, timeout=240)
            self.run(self.kind, "load", "image-archive", archive, "--name", self.name,
                     "--nodes", ",".join(nodes), timeout=240)
        finally:
            archive.unlink(missing_ok=True)

    def create(self, *objects):
        self.kube("create", "-f", "-", data=json.dumps({"apiVersion": "v1", "kind": "List", "items": objects}))

    def pod(self, name, node, image, env, command=None):
        container = {"name": name, "image": image, "imagePullPolicy": "Never",
                     "env": [{"name": key, "value": value} for key, value in env.items()]}
        if command:
            container["command"] = command
            container["volumeMounts"] = [{"name": "state", "mountPath": "/state"}]
        return {"apiVersion": "v1", "kind": "Pod", "metadata": {"name": name, "labels": {"app": name}},
                "spec": {"nodeName": node, "restartPolicy": "Never", "automountServiceAccountToken": False,
                         "activeDeadlineSeconds": 900, "terminationGracePeriodSeconds": 1,
                         "containers": [container], "volumes": [{"name": "state", "emptyDir": {}}]}}

    @staticmethod
    def service(name, port):
        return {"apiVersion": "v1", "kind": "Service", "metadata": {"name": name},
                "spec": {"selector": {"app": name}, "ports": [{"port": port, "targetPort": port}]}}

    def execute_sql(self, sql, *, master=False, missing=False):
        if self.sql_server:
            # 初始化写入经过带过滤条件的索引，sqlcmd 会话须启用 SQL Server 要求的 SET 选项。
            settings = ("SET NOCOUNT ON; SET QUOTED_IDENTIFIER ON; SET ANSI_NULLS ON; SET ANSI_PADDING ON; "
                        "SET ANSI_WARNINGS ON; SET ARITHABORT ON; SET CONCAT_NULL_YIELDS_NULL ON; SET NUMERIC_ROUNDABORT OFF;")
            return self.kube("exec", "-i", "database", "--", "sh", "-c", SQLCMD, "sqlcmd",
                             "master" if master else "fullnet", data=settings + "\nGO\n" + sql + "\nGO\n", missing=missing)
        return self.kube("exec", "-i", "database", "--", "sh", "-c",
                         'MYSQL_PWD="$MYSQL_ROOT_PASSWORD" exec mysql -h 127.0.0.1 -uroot --batch --skip-column-names fullnet',
                         data=sql, missing=missing)

    def start_dependencies(self):
        if self.sql_server:
            port = 1433
            db_env = {"ACCEPT_EULA": "Y", "MSSQL_PID": "Developer", "MSSQL_SA_PASSWORD": self.password,
                      "MSSQL_MEMORY_LIMIT_MB": "1536"}
            connection = f"Server=database,1433;Database=fullnet;User ID=sa;Password={self.password};Encrypt=True;TrustServerCertificate=True"
        else:
            port = 3306
            db_env = {"MYSQL_ROOT_PASSWORD": self.password, "MYSQL_ROOT_HOST": "%", "MYSQL_DATABASE": "fullnet"}
            connection = f"Server=database;Database=fullnet;User ID=root;Password={self.password};SslMode=Preferred"
        self.create(self.service("database", port), self.service("redis", 6379),
                    self.pod("database", self.control, self.db_image, db_env), self.pod("redis", self.control, REDIS, {}))
        eventually(lambda: self.execute_sql("SELECT 1;", master=self.sql_server, missing=True) == "1",
                   120, f"{self.provider} 未就绪")
        if self.sql_server:
            self.execute_sql("CREATE DATABASE [fullnet];", master=True)
        eventually(lambda: self.kube("exec", "redis", "--", "redis-cli", "ping", missing=True) == "PONG",
                   45, "Redis 未就绪")
        database = {"DOTNET_ENVIRONMENT": "Testing", "Database__Provider": self.provider,
                    "Database__ConnectionString": connection, "Database__CommandTimeoutSeconds": "120"}
        if not self.sql_server:
            database["Database__MySqlGuidStorageMode"] = "Binary16"
        return database

    def sql_id(self, value):
        return f"'{uuid.UUID(hex=value)}'" if self.sql_server else f"UNHEX('{value}')"

    def verify(self, worker_output, migrator_output):
        self.start()
        print("jobs_kind_stage: two dedicated worker nodes are ready", flush=True)
        worker = self.image(worker_output, "worker")
        migrator = self.image(migrator_output, "migrator")
        for image in (self.db_image, REDIS, migrator):
            self.load(image, self.control)
        self.load(worker, self.first, self.second)
        print("jobs_kind_stage: workload images are loaded on the assigned nodes", flush=True)
        self.verify_workloads(worker, migrator)

    def stop_lease_owner(self):
        victim = self.owned_container(self.first)
        self.run("docker", "kill", "--signal=KILL", victim)
        if self.run("docker", "inspect", "--format", "{{.State.Running}}", victim) != "false":
            raise RuntimeError("第一个节点仍在运行")
        return {"nodeStopped": True}

    def verify_workloads(self, worker, migrator):
        database = self.start_dependencies()
        print(f"jobs_recovery_stage: {self.provider} and Redis are ready", flush=True)
        for name in ("UuidBinaryContract", "PreV1NamingContract"):
            for flag in ("MaintenanceMode", "BackupVerified", "LegacyWritersStopped"):
                database[f"{name}__{flag}"] = "true"
            database[f"{name}__DestructiveDdlApprovalId"] = "jobs-kind-disposable-db"
        database["PreV1NamingContract__LegacyOutboxDrained"] = "true"
        migration = {**database, "Identity__EnableTokenEndpoints": "false", "Identity__Oidc__Enable": "false",
                     "Identity__EnableRemoteSuperAdministratorManagement": "false"}
        self.create(self.pod("migrator", self.control, migrator, migration, ["dotnet", "Full.NET.Host.Migrator.dll"]))
        try:
            self.kube("wait", "--for=jsonpath={.status.phase}=Succeeded", "pod/migrator",
                      f"--timeout={self.migration_timeout_seconds}s", timeout=self.migration_timeout_seconds + 20)
        except RuntimeError:
            print((self.kube("logs", "migrator", "--tail=24", missing=True) or "").replace(self.password, "[redacted]"))
            raise
        definition = self.sql_id(DEFINITION)
        execution = self.sql_id(EXECUTION)
        now = "SYSUTCDATETIME()" if self.sql_server else "UTC_TIMESTAMP(6)"
        self.execute_sql(f"""
            INSERT INTO fn_jobs_definition
                (Id, JobKey, HandlerKind, DisplayName, IsEnabled, AllowConcurrentExecutions, CreatedAtUtc, CreatedByUserId, Version)
            VALUES ({definition}, 'jobs.kind.recovery', 'jobs.test-lease-recovery', 'Kind recovery', 1, 1,
                {now}, {definition}, 1);
            INSERT INTO fn_jobs_execution (Id, JobDefinitionId, Status, TriggerKind, AttemptCount, CreatedAtUtc)
            VALUES ({execution}, {definition}, 'pending', 'manual', 0, {now});
        """)
        settings = {**database, "ASPNETCORE_ENVIRONMENT": "Testing", "ASPNETCORE_URLS": "http://0.0.0.0:8080",
                    "DOTNET_PROCESSOR_COUNT": "2", "Cache__RedisConnectionString": "redis:6379",
                    "Realtime__RedisBackplaneConnectionString": "redis:6379", "Realtime__Enabled": "false",
                    "Realtime__AllowSharedRedisInDevelopment": "true", "ConnectionStrings__redis": "redis:6379",
                    "Identity__AllowDevelopmentEphemeralSigningKey": "true", "Identity__AllowedOrigins__0": "http://localhost",
                    "Files__Local__RootPath": "/state/files", "DataProtection__KeyRingPath": "/state/keys",
                    "Jobs__Worker__BatchSize": "1", "Jobs__Worker__MaxConcurrency": "1",
                    "Jobs__Worker__LeaseSeconds": "30", "Jobs__Worker__LeaseRenewalSeconds": "5",
                    "Jobs__Worker__PollMilliseconds": "100", "RecoveryFixture__Pause": "jobs-lease-recovery",
                    "RecoveryFixture__GateFile": "/state/gate"}
        command = ["dotnet", "Full.NET.EnterpriseRequest.WorkerFixture.dll"]
        self.create(self.pod("worker-a", self.first, worker, settings, command))
        self.wait_marker("worker-a", "started")
        before = self.execution()
        self.create(self.pod("worker-b", self.second, worker, settings, command))
        self.wait_marker("worker-b", "polled")
        for pod, node in (("worker-a", self.first), ("worker-b", self.second)):
            if self.kube("get", "pod", pod, "-o", "jsonpath={.spec.nodeName}") != node:
                raise RuntimeError("Worker 未位于指定的独立节点")
        if before[:2] != ["running", "1"] or not before[2]:
            raise RuntimeError("关闭节点前任务未由第一个 Worker 独占")
        # 两个 Worker 都已轮询，再等待原领取方续租一次，避免启动耗时挤占故障观察窗口。
        def renewed():
            row = self.execution()
            if row[:3] != before[:3]:
                raise RuntimeError("注入故障前执行记录已换租约")
            return row[5] > before[5]

        eventually(renewed, 12, "故障前未观察到当前租约续期")

        fault_at = time.monotonic()
        fault = self.stop_lease_owner()
        abandoned = self.execution()
        if abandoned[:3] != ["running", "1", before[2]] or int(abandoned[3]) <= 0:
            raise RuntimeError("节点退出后旧租约没有保持到自然到期")
        print("jobs_recovery_stage: lease owner stopped with a live lease", flush=True)
        self.wait_marker("worker-b", "started", seconds=50)
        takeover_ms = round((time.monotonic() - fault_at) * 1000)
        recovered = self.execution()
        if recovered[:2] != ["running", "2"] or not recovered[2] or recovered[2] == abandoned[2]:
            raise RuntimeError("第二个节点没有以新租约接手原执行")
        started = self.kube("exec", "worker-b", "--", "head", "-n", "1", "/state/gate.started")
        if started.replace("-", "").lower() != EXECUTION:
            raise RuntimeError("第二个节点处理了不同的执行标识")
        started_at = self.kube("exec", "worker-b", "--", "tail", "-n", "1", "/state/gate.started")
        previous_expiry = datetime.fromisoformat(abandoned[5]).replace(tzinfo=timezone.utc)
        if datetime.fromisoformat(started_at) < previous_expiry:
            raise RuntimeError("第二个节点在旧租约自然到期前开始处理")
        self.kube("exec", "worker-b", "--", "touch", "/state/gate.release")
        final = eventually(lambda: (row if (row := self.execution())[0] == "succeeded" else None), 25, "接手后未成功落账")
        if final != ["succeeded", "2", "", "0", "1", "-"]:
            raise RuntimeError(f"终态与租约清理不符: {final}")
        print(json.dumps({"provider": self.provider, "nodes": [self.first, self.second], **fault,
                          "leaseRemainingAtFailureMs": int(abandoned[3]), "attempts": 2,
                          "takeoverFromFaultMs": takeover_ms, "executionIdPreserved": True,
                          "leaseCleared": True, "status": "succeeded"}), flush=True)

    def execution(self):
        execution = self.sql_id(EXECUTION)
        if self.sql_server:
            return self.execute_sql(f"""SELECT Status, AttemptCount, COALESCE(CONVERT(varchar(36), LeaseId), ''),
                COALESCE(DATEDIFF_BIG(millisecond, SYSUTCDATETIME(), SWITCHOFFSET(LeaseExpiresAtUtc, '+00:00')), 0),
                CASE WHEN FinishedAtUtc IS NULL THEN 0 ELSE 1 END,
                COALESCE(CONVERT(varchar(27), CAST(SWITCHOFFSET(LeaseExpiresAtUtc, '+00:00') AS datetime2(7)), 126), '-')
                FROM dbo.fn_jobs_execution WHERE Id={execution};""").split("|")
        return self.execute_sql(f"""SELECT Status, AttemptCount, COALESCE(HEX(LeaseId), ''),
            COALESCE(TIMESTAMPDIFF(MICROSECOND, UTC_TIMESTAMP(6), LeaseExpiresAtUtc) DIV 1000, 0),
            FinishedAtUtc IS NOT NULL, COALESCE(DATE_FORMAT(LeaseExpiresAtUtc, '%Y-%m-%dT%H:%i:%s.%f'), '-')
            FROM fn_jobs_execution WHERE Id={execution};""").split("\t")

    def wait_marker(self, pod, marker, seconds=35):
        eventually(lambda: self.kube("exec", pod, "--", "test", "-f", "/state/gate." + marker, missing=True) is not None,
                   seconds, f"{pod} 未写入 {marker} 见证标记")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--kind", default="kind")
    parser.add_argument("--provider", choices=("MySql", "SqlServer"), default="MySql")
    parser.add_argument("--worker-output", type=Path, required=True)
    parser.add_argument("--migrator-output", type=Path, required=True)
    options = parser.parse_args()
    for path, dll in ((options.worker_output, "Full.NET.EnterpriseRequest.WorkerFixture.dll"),
                      (options.migrator_output, "Full.NET.Host.Migrator.dll")):
        if not (path / dll).is_file():
            parser.error(f"找不到本轮构建产物 {dll}")
    with tempfile.TemporaryDirectory(prefix="fullnet-jobs-kind-runtime-") as directory:
        cluster = Cluster(Path(directory), options.kind, options.provider)
        try:
            cluster.verify(options.worker_output, options.migrator_output)
        except Exception:
            cluster.diagnostics()
            raise
        finally:
            cluster.cleanup()
