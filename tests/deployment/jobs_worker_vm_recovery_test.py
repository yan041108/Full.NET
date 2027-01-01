"""在既有 K3s 的隔离命名空间内验证两台来宾之间的 Jobs 租约接管。"""

import argparse
import json
import subprocess
import tempfile
from pathlib import Path

from jobs_worker_kind_recovery_test import Cluster, DOTNET, MYSQL, REDIS, SQLSERVER, eventually


RUN_LABEL = "fullnet.io/jobs-recovery-run"
RELEASE = "fullnet-production"
IMAGES = {
    MYSQL: "docker.io/library/mysql@sha256:7dcddc01f13bab2f15cde676d44d01f61fc9f99fe7785e86196dfc07d358ae2b",
    REDIS: "docker.io/library/redis@sha256:7e12a912925fd3de8ba986336c46851567615f648351c361ed57f20f06507769",
    SQLSERVER: "mcr.microsoft.com/mssql/server@sha256:c1aa8afe9b06eab64c9774a4802dcd032205d1be785b1fd51e1c0151e7",
}


class VmRecovery(Cluster):
    # 来宾共享宿主磁盘，空库执行全部迁移需要独立于故障接管观测窗口的预算。
    migration_timeout_seconds = 480

    def __init__(self, root, provider, owner, standby, worker_archive, migrator_archive, database_image, redis_image):
        super().__init__(root, None, provider)
        self.env.pop("KUBECONFIG", None)
        self.first, self.second, self.control = owner, standby, standby
        self.worker_archive = worker_archive
        self.migrator_archive = migrator_archive
        self.images = {**IMAGES, self.db_image: database_image, REDIS: redis_image}
        self.namespace_uid = None

    def kubectl(self, *args, namespace=None, **kwargs):
        command = ["sudo", "-n", "k3s", "kubectl", "--request-timeout=12s"]
        if namespace:
            command += ["--namespace", namespace]
        return self.run(*command, *args, **kwargs)

    def kube(self, *args, **kwargs):
        return self.kubectl(*args, namespace=self.name, **kwargs)

    def verify_release_available(self):
        deployments = json.loads(self.kubectl("get", "deployment", "fullnet-api-fullnet-api",
            "fullnet-worker-fullnet-worker", "-o", "json", namespace=RELEASE))["items"]
        if len(deployments) != 2 or any(item["spec"]["replicas"] != 2 or
            item["status"].get("availableReplicas") != 2 for item in deployments):
            raise RuntimeError("发布 API 和 Worker 均达到 2/2 Available 后才能执行故障验收")

    def start(self):
        self.verify_release_available()
        nodes = json.loads(self.kubectl("get", "node", self.first, self.second, "-o", "json"))["items"]
        if len({node["metadata"]["uid"] for node in nodes}) != 2 or any(
            node["spec"].get("unschedulable") or not any(
                condition["type"] == "Ready" and condition["status"] == "True"
                for condition in node["status"]["conditions"]) for node in nodes):
            raise RuntimeError("需要两台不同且可调度的 Ready 来宾节点")

        namespace = {"apiVersion": "v1", "kind": "Namespace",
                     "metadata": {"name": self.name, "labels": {RUN_LABEL: self.name}}}
        created = json.loads(self.kubectl("create", "-f", "-", "-o", "json", data=json.dumps(namespace)))
        self.namespace_uid = created["metadata"]["uid"]
        # 测试 Pod 仅互相访问并可查询集群 DNS，数据库与 Redis 使用本轮临时服务和数据。
        policy = {"apiVersion": "networking.k8s.io/v1", "kind": "NetworkPolicy", "metadata": {"name": "jobs-fixture"},
                  "spec": {"podSelector": {}, "policyTypes": ["Ingress", "Egress"],
                           "ingress": [{"from": [{"podSelector": {}}]}],
                           "egress": [{"to": [{"podSelector": {}}]}, {
                               "to": [{"namespaceSelector": {"matchLabels": {"kubernetes.io/metadata.name": "kube-system"}},
                                       "podSelector": {"matchLabels": {"k8s-app": "kube-dns"}}}],
                               "ports": [{"protocol": "UDP", "port": 53}, {"protocol": "TCP", "port": 53}]}]}}
        self.create(policy)
        print(f"jobs_vm_stage: isolated namespace {self.name} is ready", flush=True)

    def create(self, *objects):
        super().create(*objects)
        for item in objects:
            if item["kind"] != "Pod":
                continue
            name = item["metadata"]["name"]
            if name == "migrator" or name.startswith("worker-"):
                self.load_application(name, self.migrator_archive if name == "migrator" else self.worker_archive)

    def pod(self, name, node, image, env, command=None):
        item = super().pod(name, node, self.images.get(image, image), env, command)
        container = item["spec"]["containers"][0]
        container["imagePullPolicy"] = "IfNotPresent"
        memory = "2500Mi" if name == "database" and self.sql_server else "768Mi"
        container["resources"] = {"requests": {"cpu": "100m", "memory": "128Mi"},
                                  "limits": {"cpu": "2", "memory": memory}}
        item["metadata"]["labels"][RUN_LABEL] = self.name
        if name in ("database", "redis"):
            data_path = "/var/opt/mssql" if name == "database" and self.sql_server else \
                "/var/lib/mysql" if name == "database" else "/data"
            container["volumeMounts"] = [{"name": "state", "mountPath": data_path}]
            if name == "database" and self.sql_server:
                item["spec"]["securityContext"] = {"fsGroup": 10001}
        if command:
            # 保留容器入口 shell 等待 Worker，使同一 PID 命名空间内可以终止子进程并观察退出码。
            script = ('while [ ! -f /state/app.ready ]; do sleep 1; done; '
                      'dotnet "/state/app/$1" & worker=$!; echo "$worker" > /state/app.pid; wait "$worker"')
            container["command"] = ["sh", "-eu", "-c", script, "jobs-fixture", command[-1]]
        return item

    def load_application(self, pod, archive):
        eventually(lambda: self.kube("exec", pod, "--", "mkdir", "-p", "/state/app", missing=True) is not None,
                   105, f"{pod} 的测试容器未就绪")
        with archive.open("rb") as stream:
            result = subprocess.run(["sudo", "-n", "k3s", "kubectl", "--namespace", self.name,
                "exec", "-i", pod, "--", "tar", "-xzf", "-", "-C", "/state/app"],
                stdin=stream, capture_output=True, timeout=75)
        if result.returncode:
            raise RuntimeError(f"向 {pod} 传输测试构建失败 ({result.returncode})")
        self.kube("exec", pod, "--", "touch", "/state/app.ready")

    def stop_lease_owner(self):
        self.verify_release_available()
        pod = json.loads(self.kube("get", "pod", "worker-a", "-o", "json"))
        if (pod["metadata"]["namespace"] != self.name or pod["metadata"]["labels"].get(RUN_LABEL) != self.name
                or pod["spec"]["nodeName"] != self.first or pod["spec"]["restartPolicy"] != "Never"):
            raise RuntimeError("故障注入目标必须是本轮命名空间的独立测试 Worker")
        self.kube("exec", "worker-a", "--", "sh", "-eu", "-c",
                  'read -r pid < /state/app.pid; test "$pid" -gt 1; kill -KILL "$pid"', missing=True)

        def killed():
            state = json.loads(self.kube("get", "pod", "worker-a", "-o", "json"))
            if state["metadata"]["uid"] != pod["metadata"]["uid"]:
                raise RuntimeError("故障注入期间测试 Pod 身份变化")
            containers = state["status"].get("containerStatuses", [])
            return len(containers) == 1 and containers[0]["restartCount"] == 0 and \
                containers[0]["state"].get("terminated", {}).get("exitCode") == 137

        eventually(killed, 12, "未观察到测试 Worker 以 137 退出")
        return {"workerExitCode": 137, "namespace": self.name}

    def diagnostics(self):
        if self.namespace_uid:
            print(self.kube("get", "pod", "-o", "wide", missing=True) or "", flush=True)
            print(self.kube("get", "events", "--sort-by=.lastTimestamp", missing=True) or "", flush=True)
            for pod in ("database", "redis", "migrator", "worker-a", "worker-b"):
                log = self.kube("logs", pod, "--tail=12", missing=True)
                if log:
                    print(log.replace(self.password, "[redacted]"), flush=True)

    def cleanup(self):
        if self.namespace_uid is None:
            return
        raw = self.kubectl("get", "namespace", self.name, "--ignore-not-found", "-o", "json")
        if not raw:
            return
        namespace = json.loads(raw)["metadata"]
        if namespace["uid"] != self.namespace_uid or namespace["labels"].get(RUN_LABEL) != self.name:
            raise RuntimeError("仅清理本轮创建且归属已核对的命名空间")
        self.kubectl("delete", "namespace", self.name, "--wait=true", "--timeout=75s", timeout=85)
        if self.kubectl("get", "namespace", self.name, "--ignore-not-found", "-o", "name"):
            raise RuntimeError("测试命名空间尚未清理")
        print(f"jobs_vm_stage: namespace {self.name} removed", flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--provider", choices=("SqlServer", "MySql"), required=True)
    parser.add_argument("--owner-node", required=True)
    parser.add_argument("--standby-node", required=True)
    parser.add_argument("--worker-archive", type=Path, required=True)
    parser.add_argument("--migrator-archive", type=Path, required=True)
    parser.add_argument("--database-image", help="预先导入的测试数据库镜像引用")
    parser.add_argument("--redis-image", default=IMAGES[REDIS], help="预先导入的测试 Redis 镜像引用")
    parser.add_argument("--runtime-image", default=DOTNET, help="预先导入到两台来宾的 .NET 运行时镜像引用")
    args = parser.parse_args()
    if args.owner_node == args.standby_node or not all(
        archive.is_file() for archive in (args.worker_archive, args.migrator_archive)):
        parser.error("需要不同的来宾节点以及两个独立构建包")
    with tempfile.TemporaryDirectory(prefix="fullnet-jobs-vm-") as directory:
        database = args.database_image or IMAGES[SQLSERVER if args.provider == "SqlServer" else MYSQL]
        recovery = VmRecovery(Path(directory), args.provider, args.owner_node, args.standby_node,
                              args.worker_archive, args.migrator_archive, database, args.redis_image)
        try:
            recovery.start()
            recovery.verify_workloads(args.runtime_image, args.runtime_image)
        except Exception:
            recovery.diagnostics()
            raise
        finally:
            recovery.cleanup()
        recovery.verify_release_available()
