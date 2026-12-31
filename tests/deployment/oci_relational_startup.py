"""在独立内网用 PostgreSQL 或 Oracle 校验候选镜像的启动与迁移。"""
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import re
import secrets
import time


DATABASE = "fullnet_candidate"
ORACLE_USER = "FULLNET_CANDIDATE"
ORACLE_PDB = "FREEPDB1"


def structured_events(log):
    """迁移日志也包含面向操作者的纯文本，只读取结构化事件。"""
    for line in log.splitlines():
        try:
            event = json.loads(line)
        except json.JSONDecodeError:
            continue
        if isinstance(event, dict):
            yield event


def migration_script_count(log):
    """只信任 Migrator 本次完成事件附带的结构化脚本数。"""
    counts = [event.get("ExecutedScriptCount") for event in structured_events(log)
              if event.get("@mt") == "Database migration completed with {ExecutedScriptCount} executed scripts"]
    return counts[0] if len(counts) == 1 and type(counts[0]) is int and counts[0] >= 0 else None


def replay_executed_no_scripts(log):
    return migration_script_count(log) == 0


def load_fixture(name):
    spec = importlib.util.spec_from_file_location(name, Path(__file__).with_name(name + ".py"))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


def client_command(probe, *command):
    """对照使用数据库原生客户端保留失败类型，业务进程的日志按生产规则脱敏。"""
    if probe is None:
        return command
    return ("sh", "-c", 'status=0; "$@" 2>&1 || status=$?; printf "\\nprobe_exit=%s\\n" "$status"',
            "candidate", *command)


def verify(root, run, network, containers, probe_hosts, provider):
    """校验空库基线、迁移重跑、Worker/API 健康与正常退出。"""
    environment = os.environ.get("HOST_ENVIRONMENT", "Testing")
    if provider not in ("PostgreSql", "Oracle") or environment not in ("Testing", "Production"):
        raise RuntimeError("candidate_relational_scope_invalid")
    state = root / "host-owned.json"
    if state.exists() or run("network", "ls", "-q", "--filter", "name=^" + network + "$") or any(
            run("ps", "-aq", "--filter", "name=^/" + name + "$") for name in containers.values()):
        raise RuntimeError("startup_resources_already_exist")

    postgres = provider == "PostgreSql"
    reference = "postgres:17-alpine" if postgres else "gvenzl/oracle-free:23-slim-faststart"
    password = "Fn9!" + secrets.token_hex(24)
    db_name = containers["database"]
    bootstrap_password = "Fn9!" + secrets.token_hex(24)
    owned = {"network": None, "containers": []}
    host_env, database_env = (root / name for name in ("host.env", "database.env"))
    root.chmod(0o700)
    production = load_fixture("oci_production_assets").prepare(
        root, db_name, containers["redis"], password, provider) if environment == "Production" else None
    tls = load_fixture("oci_relational_tls") if production else None
    tls_enabled = False

    def save():
        state.write_text(json.dumps(owned))

    def start(role, *arguments):
        name = containers[role]
        owned["containers"].append(name)
        save()
        return run("run", "-d", "--name", name, "--label", "fullnet.candidate-startup=" + network,
                   "--network", network, *arguments, timeout=90)

    def image(role):
        return "fullnet-oci-import-" + role + ":" + os.environ["GITHUB_RUN_ID"]

    def pg_query(query, probe=None):
        options = ["-e", "PGSSLMODE=disable"]
        if tls_enabled and probe != "plaintext":
            options = ["-e", "PGSSLMODE=verify-full", "-e", "PGSSLROOTCERT=/var/lib/postgresql/data/candidate-ca.crt"]
        endpoint = ("candidate-wrong-identity" if probe == "identity" else db_name) if tls_enabled else "127.0.0.1"
        return run("exec", "-e", "PGPASSWORD=" + password, *options, db_name,
                   *client_command(probe, "psql", "-XqAt", "-v", "ON_ERROR_STOP=1", "-h", endpoint,
                                   "-U", DATABASE, "-d", DATABASE, "-c", query), timeout=10)

    def oracle_query(query, admin=False, cdb=False, probe=None):
        if admin or cdb:
            login = "/ as sysdba"
            session = "" if cdb else "alter session set container=" + ORACLE_PDB + ";\n"
        else:
            if tls_enabled and probe != "plaintext":
                expected = "candidate-wrong-identity" if probe == "identity" else None
                endpoint = '"' + tls.oracle_address(db_name, ORACLE_PDB, expected) + '"'
            else:
                endpoint = (db_name if tls_enabled else "localhost") + ":1521/" + ORACLE_PDB
            login, session = "/nolog", 'connect ' + ORACLE_USER + '/"' + password + '"@' + endpoint + "\n"
        options = ["-e", "TNS_ADMIN=" + tls.ORACLE_TLS_DIRECTORY + "/client-net"] if tls_enabled and not (admin or cdb) else []
        return run("exec", "-i", *options, db_name, *client_command(probe, "sqlplus", "-L", "-s", login), timeout=15, input_text=(
            "whenever sqlerror exit failure\nwhenever oserror exit failure\n"
            "set heading off feedback off pagesize 0 linesize 1000 trimout on verify off echo off\n" +
            session + query + "\nexit\n"))

    if postgres:
        connection = f"Host={db_name};Port=5432;Database={DATABASE};Username={DATABASE};Password={password}"
        plain_connection = connection + ";SSL Mode=Disable"
        if production:
            connection += ";SSL Mode=VerifyFull;Root Certificate=/var/fullnet/pki/ca.crt"
            wrong_identity = connection.replace(f"Host={db_name};", "Host=candidate-wrong-identity;", 1)
        else:
            connection = plain_connection
        database_settings = [f"POSTGRES_DB={DATABASE}", f"POSTGRES_USER={DATABASE}", "POSTGRES_PASSWORD=" + password]
        query = pg_query
        initial_count = "SELECT count(*) FROM pg_tables WHERE schemaname = current_schema()"
    else:
        credentials = f";User Id={ORACLE_USER};Password={password}"
        plain_connection = f"Data Source={db_name}:1521/{ORACLE_PDB}" + credentials
        if production:
            connection = "Data Source=" + tls.oracle_address(db_name, ORACLE_PDB) + credentials + ";Wallet_Location=/var/fullnet/pki"
            wrong_identity = ("Data Source=" + tls.oracle_address(db_name, ORACLE_PDB, "candidate-wrong-identity")
                              + credentials + ";Wallet_Location=/var/fullnet/pki")
        else:
            connection = plain_connection
        database_settings = ["ORACLE_PASSWORD=" + password, "APP_USER=" + ORACLE_USER, "APP_USER_PASSWORD=" + password]
        query = oracle_query
        initial_count = "SELECT count(*) FROM user_tables;"

    try:
        database_env.write_text("\n".join(database_settings) + "\n")
        settings = [
            "DOTNET_ENVIRONMENT=" + environment, "ASPNETCORE_ENVIRONMENT=" + environment, "ASPNETCORE_URLS=http://+:8080",
            "Database__Provider=" + provider,
            "Identity__AllowedOrigins__0=http://localhost", "Tenancy__HostDomains__0=localhost",
            "Identity__Bootstrap__Username=candidate-admin", "Identity__Bootstrap__Password=" + bootstrap_password,
            "Realtime__Enabled=false", "Files__Local__RootPath=/tmp/files",
            "CodeGeneration__Artifacts__RootDirectory=/tmp/codegen",
        ]
        if production:
            # 凭据仅供内网中的 Production 配置校验，应用不会向云存储发起外部调用。
            settings += ["Files__S3__AccessKeyId=candidate-startup", "Files__S3__SecretAccessKey=" + password,
                         "Files__Oss__AccessKeyId=candidate-startup", "Files__Oss__AccessKeySecret=" + password]
            if not postgres:
                settings.append("SSL_CERT_FILE=/var/fullnet/pki/ca.crt")
        else:
            settings += ["Identity__AllowDevelopmentEphemeralSigningKey=true", "Identity__RequireSecureCookies=false",
                         "DataProtection__KeyRingPath=/tmp/keys"]
        host_env.write_text("\n".join([*settings, "Database__ConnectionString=" + connection]) + "\n")
        for path in (host_env, database_env):
            path.chmod(0o600)

        try:
            source = json.loads(run("image", "inspect", reference))[0]
        except RuntimeError:
            run("pull", reference, timeout=300)
            source = json.loads(run("image", "inspect", reference))[0]
        owned["network"] = network
        save()
        run("network", "create", "--internal", "--label", "fullnet.candidate-startup=" + network, network)
        start("database", "--memory", "1g" if postgres else "2560m", "--cpus", "2",
              "--env-file", str(database_env), *(["--network-alias", "candidate-wrong-identity"] if production else []),
              source["Id"])

        def wait_database(statement, expected):
            deadline = time.monotonic() + 180
            while time.monotonic() < deadline:
                try:
                    if query(statement).lower() == expected:
                        return
                except RuntimeError:
                    pass
                time.sleep(1)
            raise RuntimeError("candidate_database_not_ready")

        wait_database("SELECT 1" if postgres else "SELECT 1 FROM dual;", "1")
        if query(initial_count) != "0":
            raise RuntimeError("candidate_initial_database_not_empty")
        if not postgres:
            oracle_query("grant execute on sys.dbms_lock to " + ORACLE_USER + ";\n"
                         "grant execute on sys.dbms_crypto to " + ORACLE_USER + ";", admin=True)

        shared = ["--read-only", "--tmpfs", "/tmp:rw,nosuid,nodev,mode=1777,size=128m", "--tmpfs",
                  "/tmp/codegen:rw,nosuid,nodev,uid=1654,gid=1654,mode=0700,size=16m", "--memory", "768m",
                  "--cpus", "1", "--pids-limit", "128", "--cap-drop", "ALL", "--security-opt",
                  "no-new-privileges", "--env-file", str(host_env)]
        evidence = None
        if production:
            pki = root / "production-private" / "database"
            if postgres:
                tls.install_postgresql(run, db_name, pki)
            else:
                owned["containers"].append(containers["wallet"])
                save()
                tls.install_oracle(run, db_name, pki, password, oracle_query, containers["wallet"], network)
            tls_enabled = True
            transport = "tls" if postgres else "tcps"
            if postgres:
                wait_database("SELECT ssl FROM pg_stat_ssl WHERE pid=pg_backend_pid()", "t")
            else:
                wait_database("SELECT sys_context('USERENV','NETWORK_PROTOCOL') FROM dual;", transport)
            try:
                redis = json.loads(run("image", "inspect", "redis:8.6"))[0]
            except RuntimeError:
                run("pull", "redis:8.6", timeout=240)
                redis = json.loads(run("image", "inspect", "redis:8.6"))[0]
            start("redis", "--memory", "128m", "--cpus", "1", "--pids-limit", "64", *production["redisArguments"],
                  redis["Id"], "redis-server", "/candidate-redis.conf")
            shared += production["hostArguments"]
            identity_error = r"does not match host name" if postgres else r"ORA-2900[34]|ORA-29024"
            plaintext_error = r"pg_hba.conf rejects.*no encryption" if postgres else r"ORA-12541"
            rejection_cases = (("identity", wrong_identity, identity_error), ("plaintext", plain_connection, plaintext_error))
            exception_types = ("NpgsqlException", "PostgresException") if postgres else ("OracleException",)
            select_one = "SELECT 1" if postgres else "SELECT 1 FROM dual;"
            for probe, rejected_connection, expected_error in rejection_cases:
                role = "tls-" + probe
                diagnostic, _, status = query(select_one, probe=probe).rpartition("\n")
                if not re.fullmatch(r"probe_exit=[1-9][0-9]*", status) or not re.search(expected_error, diagnostic, re.IGNORECASE):
                    raise RuntimeError("candidate_database_client_rejection_not_verified_" + role)
                control = root / (role + ".env")
                try:
                    control.write_text("Database__ConnectionString=" + rejected_connection + "\n")
                    control.chmod(0o600)
                    start(role, *shared, "--env-file", str(control), image("migrator"), "--seed", "baseline")
                    exit_code = run("wait", containers[role], timeout=90)
                    events = structured_events(run("logs", containers[role]))
                    if not re.fullmatch(r"[1-9][0-9]*", exit_code) or not any(
                            event.get("ErrorCode") == "migrator.migration.failed" and event.get("ExceptionType") in exception_types
                            for event in events):
                        raise RuntimeError("candidate_database_rejection_not_verified_" + role)
                finally:
                    control.unlink(missing_ok=True)
            if query(initial_count) != "0":
                raise RuntimeError("candidate_tls_control_modified_database")
            evidence = {**production["evidence"], "databaseTransport": transport,
                        "databaseTlsIdentityMode": "VerifyFull" if postgres else "ServerCertificateDn",
                        "databaseIdentityMismatchRejected": True, "databasePlaintextRejected": True,
                        "redisImageId": redis["Id"], "redisRepoDigests": redis["RepoDigests"]}
        start("migrator", *shared, image("migrator"), "--seed", "baseline")
        if run("wait", containers["migrator"], timeout=300) != "0":
            raise RuntimeError("candidate_migration_failed")
        # 以两次真实进程的迁移日志为准，只有第二次零脚本且原 journal 完整时才签发重跑通过。
        journal_query = "SELECT ScriptName || ':' || ScriptHash FROM SchemaVersions ORDER BY ScriptName"
        journal = query(journal_query if postgres else journal_query + ";")
        if not journal:
            raise RuntimeError("candidate_migration_journal_missing")
        if evidence is not None:
            first_count = migration_script_count(run("logs", containers["migrator"]))
            if first_count != len(journal.splitlines()):
                raise RuntimeError("candidate_initial_migration_count_mismatch")
            evidence["initialExecutedScripts"] = first_count
        replay = run("start", "-a", containers["migrator"], timeout=300)
        if not replay_executed_no_scripts(replay) or query(
                journal_query if postgres else journal_query + ";") != journal:
            raise RuntimeError("candidate_migration_replay_mismatch")
        if evidence is not None:
            evidence["replayExecutedScripts"] = 0
        checks = probe_hosts(containers, network, start, shared, image, startup_order=("worker", "api"))
        return {"environment": environment, "provider": provider, "databaseImageId": source["Id"],
                "databaseRepoDigests": source["RepoDigests"], "initialEmptyDatabaseVerified": True,
                "migrationJournalCount": len(journal.splitlines()), "migrationReplayVerified": True,
                "migrationJournalSha256": hashlib.sha256(journal.encode()).hexdigest(),
                "hosts": checks, "runtimeStartupVerified": True, "databaseMigrationVerified": True,
                "productionConfigurationVerified": bool(production),
                **({"tlsServerIdentityVerified": True, "productionEvidence": evidence} if production else {})}
    except Exception:
        for role in ("migrator", "worker", "api", "database", "tls-identity", "tls-plaintext"):
            if role not in containers:
                continue
            name = containers[role]
            if name in owned["containers"] and run("ps", "-aq", "--filter", "name=^/" + name + "$"):
                try:
                    details = run("logs", "--tail", "30", name)
                except RuntimeError:
                    continue
                print("candidate_host_diagnostic: " + role + "\n" + details.replace(
                    password, "[redacted]").replace(bootstrap_password, "[redacted]")[-8192:], flush=True)
        raise
    finally:
        for path in (host_env, database_env):
            path.unlink(missing_ok=True)
