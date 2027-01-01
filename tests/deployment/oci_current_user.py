#!/usr/bin/env python3
"""使用同一源码的正式 OCI 候选和原生 API 核对租户资料、投影 SQL 与会话撤销。"""
import argparse
import hashlib
import http.cookies
import json
import secrets
import time
import urllib.error
import urllib.request
import urllib.parse
import uuid
from pathlib import Path
from types import SimpleNamespace

from oci_relational_upgrade import ADMIN, LABEL, RUNTIME_MODULES, Upgrade, candidate_binding, image_id, run


class SessionContract:
    def __init__(self, address):
        self.address = f"http://{address}:8080"
        self.client = urllib.request.build_opener(urllib.request.ProxyHandler({}))
        self.profile_requests = 0

    def request(self, method, path, status, *, token=None, payload=None, cookies=None, host="localhost"):
        headers = {"Host": host, "Origin": "http://localhost"}
        if token:
            headers["Authorization"] = f"Bearer {token}"
        if cookies:
            headers["Cookie"] = "; ".join(f"{name}={value}" for name, value in cookies.items())
            headers["X-CSRF-Token"] = cookies["fullnet-csrf"]
        body = json.dumps(payload).encode("utf-8") if payload is not None else None
        if body is not None:
            headers["Content-Type"] = "application/json"
        message = urllib.request.Request(self.address + path, body, headers, method=method)
        try:
            response = self.client.open(message, timeout=25)
        except urllib.error.HTTPError as error:
            response = error
        with response:
            if response.status != status:
                try:
                    code = json.loads(response.read(4096)).get("code", "")
                except (ValueError, AttributeError):
                    code = ""
                raise RuntimeError(f"{method} {path} on {host}: expected {status}, got {response.status} ({code})")
            raw = response.read() if status < 400 else b""
            received = http.cookies.SimpleCookie()
            for value in response.headers.get_all("Set-Cookie", []):
                received.load(value)
            issued = {name: received[name].value for name in ("fullnet-refresh", "fullnet-csrf") if name in received}
            return (json.loads(raw) if raw else None), issued

    def login(self, username, password):
        credentials, cookies = self.request("POST", "/api/v1/auth/login", 200,
                                            payload={"username": username, "password": password})
        if not credentials or not all(cookies.get(name) for name in ("fullnet-refresh", "fullnet-csrf")):
            raise RuntimeError("Login did not issue both test session cookies")
        return credentials["accessToken"], cookies

    def me(self, token, status=200, host="localhost"):
        profile, _ = self.request("GET", "/api/v1/me", status, token=token, host=host)
        self.profile_requests += 1
        return profile

    def wait_for_profile_metrics(self, sql_snapshot):
        # OTLP 导出与指标入库异步，先确认此前的探测都已进入计数，再打开测量窗口。
        deadline = time.monotonic() + 30
        while True:
            snapshot = sql_snapshot()
            if snapshot.get(STATEMENTS[0], 0) >= self.profile_requests:
                return snapshot
            if time.monotonic() >= deadline:
                raise RuntimeError(f"Profile SQL telemetry did not reach {self.profile_requests} issued requests: {snapshot}")
            time.sleep(1)

    def tenant(self, admin, suffix):
        code = f"me-proof-{suffix}"
        domain = code + ".localhost"
        tenant, _ = self.request("POST", "/api/v1/tenancy/tenants", 201, token=admin,
                                payload={"identifier": code, "name": "Current user proof", "domain": domain})
        return tenant["id"], domain

    def prepare(self, admin, admin_password, suffix):
        tenant, domain = self.tenant(admin, suffix + "-first")
        _, foreign_domain = self.tenant(admin, suffix + "-second")
        username = "tenant-me-" + suffix
        label = "租户当前用户验证"
        initial = "Init!9" + secrets.token_urlsafe(20)
        account, _ = self.request("POST", "/api/v1/identity/users", 201, token=admin,
                                 payload={"username": username, "displayName": label, "password": initial})
        owners, _ = self.request("POST", f"/api/v1/tenancy/tenants/{tenant}/initialize-identity", 200, token=admin,
                                 payload={"owner": {"username": username}, "currentPassword": admin_password})
        if not any(person["userId"] == account["id"] and person["status"].lower() == "active" for person in owners):
            raise RuntimeError("The tenant owner fixture was not activated")
        return tenant, domain, foreign_domain, username, label, initial, account["id"]

    def prove(self, admin, prepared, sql_snapshot):
        tenant, domain, foreign_domain, username, label, initial, account_id = prepared
        changed = "Final!9" + secrets.token_urlsafe(20)
        first, cookies = self.login(username, initial)
        pending = self.me(first)
        if pending["id"] != account_id or pending["passwordChangeRequired"] is not True:
            raise RuntimeError("Current-user projection did not expose the initial password-change requirement")
        changed_credentials, changed_cookies = self.request(
            "POST", "/api/v1/me/password", 200, token=first, cookies=cookies,
            payload={"currentPassword": initial, "newPassword": changed})
        updated = changed_credentials["accessToken"]
        self.me(first, 401)
        cookies = changed_cookies
        if not all(cookies.get(name) for name in ("fullnet-refresh", "fullnet-csrf")):
            updated, cookies = self.login(username, changed)
        result, _ = self.request("PUT", "/api/v1/tenancy/context", 200, token=updated, payload={"tenantId": tenant})
        tenant_token = result["accessToken"]
        expected_scope = "tenant:" + uuid.UUID(tenant).hex
        established = self.me(tenant_token, host=domain)
        if (established["id"] != account_id or established["tenantId"] != tenant
                or established["scope"] != expected_scope or established["username"] != username
                or established["displayName"] != label or established["actorScope"] != "host"
                or established["isSuperAdministrator"] is not False or not established["permissions"]
                or established["profileVersion"] < 1 or not established["preferredLocale"]
                or established["passwordChangeRequired"] is not False):
            raise RuntimeError("Current-user response did not match the verified tenant membership and profile")
        self.me(tenant_token, 403, host=foreign_domain)
        self.me(updated, 401)
        before = self.wait_for_profile_metrics(sql_snapshot)
        if before.get(STATEMENTS[0], 0) != self.profile_requests:
            raise RuntimeError(f"Expected one projected SQL for each completed preflight request: {before}")
        for _ in range(12):
            if self.me(tenant_token, host=domain) != established:
                raise RuntimeError("The resolved profile changed during repeated reads")
        current = self.wait_for_profile_metrics(sql_snapshot)
        deltas = [current.get(name, 0) - before.get(name, 0) for name in STATEMENTS]
        if deltas != [12, 0, 0]:
            raise RuntimeError(f"Expected exactly one projected SQL per tenant read: {deltas}")
        self.request("POST", "/api/v1/auth/logout", 204, cookies=cookies)
        self.me(tenant_token, 401, host=domain)
        host_profile = self.me(admin)
        if host_profile["tenantId"] is not None or host_profile["actorScope"] != "host":
            raise RuntimeError("Tenant logout invalidated the independent host control")
        return {
            "tenantId": tenant, "tenantUserId": account_id, "sourceActorScope": "host", "effectiveScope": expected_scope,
            "profileVersion": established["profileVersion"], "preferredLocale": established["preferredLocale"],
            "permissionCount": len(established["permissions"]),
            "permissionsSha256": hashlib.sha256("\n".join(sorted(established["permissions"])).encode()).hexdigest(),
            "tenantRead": 200, "foreignTenantHost": 403, "previousPasswordSession": 401,
            "previousScopeSession": 401, "logout": 204, "revokedSession": 401, "hostControl": 200,
            "projectedReadCount": 12, "statementDeltas": dict(zip(STATEMENTS, deltas))
        }


STATEMENTS = (
    "identity.find_current_user_access_session_by_id",
    "identity.find_access_session_validation_by_id",
    "identity.find_profile_by_verified_identity",
)

class CurrentUserVerification(Upgrade):
    def verify(self, native_api, native_receipt):
        run("network", "create", "--internal", "--label", LABEL + "=" + self.network, self.network)
        self.start_database()
        self.migrate("new", "baseline", "--seed", "baseline")
        self.db.grant_runtime()
        # 夹具准备需要开通租户和账号。准备进程退出后，两个验收进程均使用原运行账号授权。
        setup_api = self.start_api("setup", metrics=None, native_api=None)
        setup = SessionContract(self.healthy(setup_api))
        admin, _ = setup.login(ADMIN, self.boot_password)
        prepared = {mode: setup.prepare(admin, self.boot_password, mode) for mode in ("oci", "native")}
        run("stop", "--time", "20", setup_api, timeout=28)
        if run("wait", setup_api, timeout=12) != "0":
            raise RuntimeError("current_user_fixture_setup_graceful_stop_failed")
        run("rm", "-v", setup_api)
        receipts = {}
        for mode in ("oci", "native"):
            metrics = self.start(
                mode + "-metrics", "--memory", "512m", "--cpus", "1",
                image_id("victoriametrics/victoria-metrics:v1.159.0"),
                "-search.latencyOffset=0s", "-retentionPeriod=1d", "-storageDataPath=/victoria-metrics-data",
                "-opentelemetry.usePrometheusNaming",
            )
            receipt = self.verify_api(mode, metrics, native_api, native_receipt, prepared[mode])
            receipts[mode] = receipt
            run("rm", "-f", "-v", metrics)
            print(f"current_user_session_verified: {self.provider}/{mode}", flush=True)
        for key in ("sourceActorScope", "profileVersion", "preferredLocale", "permissionCount", "permissionsSha256"):
            if receipts["oci"][key] != receipts["native"][key]:
                raise RuntimeError("current_user_profile_changed_" + key)
        return receipts

    def start_api(self, mode, metrics, native_api, *, capacity_address=None):
        settings = {
            "DOTNET_ENVIRONMENT": "Testing", "ASPNETCORE_ENVIRONMENT": "Testing", "ASPNETCORE_URLS": "http://+:8080",
            "Database__Provider": self.provider,
            "Database__ConnectionString": self.db.connection("owner" if mode == "setup" else "api"),
            "Identity__AllowedOrigins__0": "http://localhost", "Tenancy__HostDomains__0": "localhost",
            "Identity__AllowDevelopmentEphemeralSigningKey": "true", "Identity__RequireSecureCookies": "false",
            "Realtime__Enabled": "false", "Files__Local__RootPath": "/tmp/files",
            "DataProtection__KeyRingPath": "/tmp/keys", "CodeGeneration__Artifacts__RootDirectory": "/tmp/codegen",
            "Cache__RedisConnectionString": self.network + "-redis:6379,password=" + self.redis_password,
            "Notifications__Worker__Enabled": "false", "Files__UploadReconciliation__Enabled": "false",
            "Files__ActiveReferenceClaimReconciliation__Enabled": "false",
            "Files__TenantResourceReconciliation__Enabled": "false",
            **{f"FullNet__Modules__Enabled__{index}": module for index, module in enumerate(RUNTIME_MODULES)},
        }
        if metrics is not None:
            settings.update(OTEL_METRIC_EXPORT_INTERVAL="1000", OTEL_EXPORTER_OTLP_METRICS_PROTOCOL="http/protobuf",
                            OTEL_EXPORTER_OTLP_METRICS_ENDPOINT=f"http://{metrics}:8428/opentelemetry/v1/metrics")
        if capacity_address:
            settings.update(
                Tenancy__HostDomains__1=capacity_address,
                Identity__AccessTokenMinutes="60", RateLimiting__GlobalApiPermitLimitPerMinute="2000000",
                RateLimiting__MaxConcurrentInFlightRequests="2600", ApiServerLimits__MaxConcurrentConnections="4600",
                DatabaseCapacity__Enabled="true", DatabaseCapacity__HostRole="Api",
                DatabaseCapacity__PermitLimit="88", DatabaseCapacity__QueueLimit="256",
                DatabaseCapacity__ExpectedMaxPoolSize="96", DatabaseCapacity__HealthReserve="2",
                DatabaseCapacity__AuthorizationReadReserve="4", DatabaseCapacity__ApiMaxReplicas="1",
                DatabaseCapacity__ApiMaxPoolSize="96", DatabaseCapacity__WorkerMaxReplicas="1",
                DatabaseCapacity__WorkerMaxPoolSize="16", DatabaseCapacity__MigrationReserve="4",
                DatabaseCapacity__TotalBudget="116", OTEL_RESOURCE_ATTRIBUTES=f"database.provider={self.provider}",
            )
            settings["Database__ConnectionString"] += ";Maximum Pool Size=96" if self.db.postgres else ";Max Pool Size=96"
        image = self.candidate["roles"]["api"]["imageId"]
        environment = [flag for key, value in settings.items() for flag in ("-e", f"{key}={value}")]
        entrypoint = []
        if mode == "native":
            entrypoint = ["--mount", f"type=bind,source={native_api},target=/native-api,readonly",
                          "--entrypoint", "/native-api"]
        network_address = ["--ip", capacity_address] if capacity_address else []
        api_cpu_limit = min(8, int(run("info", "--format", "{{.NCPU}}"))) if capacity_address else 2
        return self.start(mode + "-api", "--read-only", "--tmpfs", "/tmp:rw,nosuid,nodev,mode=1777,size=128m",
                          "--tmpfs", "/tmp/codegen:rw,nosuid,nodev,uid=1654,gid=1654,mode=0700,size=16m",
                          "--memory", "3g" if capacity_address else "2g", "--cpus", str(api_cpu_limit),
                          "--pids-limit", "192", "--cap-drop", "ALL",
                          "--security-opt", "no-new-privileges", "--user", "1654", "--workdir", "/app",
                          *network_address, *entrypoint, *environment, image)

    def verify_api(self, mode, metrics, native_api, native_receipt, prepared):
        api = self.start_api(mode, metrics, native_api)
        image = self.candidate["roles"]["api"]["imageId"]
        host = self.healthy(api)
        running = json.loads(run("inspect", api))[0]
        expected_executable = "/native-api" if mode == "native" else "dotnet"
        if running["Image"] != image or running["Path"] != expected_executable:
            raise RuntimeError("current_user_runtime_identity_mismatch")
        if mode == "native" and run("exec", api, "sha256sum", "/native-api").split()[0] != native_receipt["elfSha256"]:
            raise RuntimeError("current_user_running_elf_digest_mismatch")
        contract = SessionContract(host)
        token, _ = contract.login(ADMIN, self.boot_password)
        url = f"http://{self.address(metrics)}:8428/api/v1/query?" + urllib.parse.urlencode(
            {"query": 'fullnet_data_sql_executions_total{outcome="success"}'})

        def sql_snapshot():
            with self.client.open(url, timeout=10) as response:
                rows = json.load(response)["data"]["result"]
            return {name: sum(round(float(row["value"][1])) for row in rows
                              if row["metric"]["statement_name"] == name) for name in STATEMENTS}

        proof = contract.prove(token, prepared, sql_snapshot)
        run("stop", "--time", "20", api, timeout=28)
        proof["apiStopExitCode"] = int(run("wait", api, timeout=12))
        if proof["apiStopExitCode"] != 0:
            raise RuntimeError("current_user_api_graceful_stop_failed")
        run("rm", "-v", api)
        return dict(proof, pid1=running["Path"], apiImageId=image,
                    elfSha256=native_receipt["elfSha256"] if mode == "native" else None)


def verify_native_artifact(root, source, jit_run):
    receipt = json.loads((root / "candidate.json").read_bytes())
    binary = (root / "publish" / "Full.NET.Host.Api").resolve(strict=True)
    with binary.open("rb") as stream:
        digest = hashlib.file_digest(stream, "sha256").hexdigest()
    if (receipt["sourceCommit"] != source or str(receipt["jitRunId"]) != str(jit_run)
            or receipt["runtimeIdentifier"] != "linux-x64" or receipt["oracleNative"] is not True
            or receipt["warningGatePassed"] is not True or receipt["elfSha256"] != digest
            or receipt["bytes"] != binary.stat().st_size):
        raise RuntimeError("current_user_native_provenance_mismatch")
    binary.chmod(0o555)
    return binary, receipt


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--import-receipt", required=True, type=Path)
    parser.add_argument("--candidate", required=True, type=Path)
    parser.add_argument("--native", required=True, type=Path)
    parser.add_argument("--output", required=True, type=Path)
    args = parser.parse_args()
    candidate = candidate_binding(args.import_receipt, args.candidate)
    jit_run = json.loads(args.candidate.read_bytes())["jitRunId"]
    native, native_receipt = verify_native_artifact(args.native, candidate["sourceCommit"], jit_run)
    for provider in ("PostgreSql", "Oracle"):
        scenario = CurrentUserVerification(SimpleNamespace(controller=None), provider, {"candidate": candidate})
        try:
            data = scenario.verify(native, native_receipt)
            receipt = {"provider": provider, "candidate": candidate, "jitRunId": jit_run,
                       "nativeSha256": native_receipt["elfSha256"], "sessions": data}
            (args.output / (provider + ".current-user.json")).write_text(json.dumps(receipt, indent=2) + "\n")
        except Exception:
            scenario.diagnostics()
            raise
        finally:
            scenario.close()


if __name__ == "__main__":
    main()
