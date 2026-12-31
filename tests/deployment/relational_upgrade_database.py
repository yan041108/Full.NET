"""存量升级回归的独立数据库、按角色授权与可观测 DDL 中断。"""
import re

from oci_relational_startup import client_command


OWNER = "fullnet_owner"
DATABASE = "fullnet_upgrade"
INDEX = "ix_fn_growth_referral_commitment_tenantid_productcode_a_bce372f9"
TARGET = "430_GrowthReferralObservations.sql"
TARGET_TABLE = "fn_growth_referral_observation"
OCI_TARGET = "384_DocumentShareCreation.sql"
OCI_TARGET_TABLE = "fn_document_share"
OCI_TARGET_INDEX = "ux_fn_document_share_documentid_actoruserid_requestkey"
OCI_TARGET_COLUMNS = ("actoruserid", "requestkey")
OWNERSHIP = "fn_messaging_stream_ownership"

# 授权只覆盖本回归的会话、站内信和 Outbox 路径，迁移表对宿主只读。
READ_CONTRACT = {"schemaversions", "fn_uuid_contract_state"}
API_READ = READ_CONTRACT | {OWNERSHIP,
    "fn_identity_user", "fn_identity_user_profile", "fn_identity_user_role", "fn_identity_role",
    "fn_identity_role_permission", "fn_identity_role_field_grant", "fn_identity_role_data_scope_unit",
    "fn_identity_tenant_member", "fn_tenancy_tenant", "fn_tenancy_settings", "fn_settings_config_entry",
    "fn_identity_registration_policy", "fn_identity_user_totp", "fn_identity_user_mfa_recovery_code",
    "fn_notifications_inbox_message", "fn_identity_refresh_session", "fn_identity_browser_session",
}
API_INSERT = {
    "fn_notifications_inbox_message", "fn_outbox_message", "fn_identity_refresh_session",
    "fn_identity_browser_session", "fn_identity_auth_audit", "fn_auditing_access_log",
    "fn_auditing_operation_log", "fn_auditing_exception_log",
}
API_UPDATE = {"fn_identity_user", "fn_identity_browser_session", "fn_identity_refresh_session"}
WORKER_READ = READ_CONTRACT | {OWNERSHIP,
    "fn_outbox_message", "fn_settings_config_entry", "fn_organization_registration_assignment",
    "fn_organization_user_unit", "fn_identity_member_seat_operation", "fn_files_read_capability",
    "fn_files_file_reference_claim", "fn_identity_signature_nonce", "fn_identity_oauth_authorization_state",
    "fn_notifications_inbox_message", "fn_tenancy_tenant_subscription",
}
WORKER_UPDATE = {"fn_outbox_message", "fn_files_read_capability"}
WORKER_DELETE = {"fn_identity_signature_nonce", "fn_identity_oauth_authorization_state"}


class UpgradeDatabase:
    """使用原生客户端执行夹具控制操作，宿主连接始终使用独立账号。"""

    def __init__(self, run, container, provider, passwords, oci_candidate=False):
        self.run = run
        self.container = container
        self.postgres = provider == "PostgreSql"
        self.passwords = passwords
        self.target = OCI_TARGET if oci_candidate else TARGET
        self.target_table = OCI_TARGET_TABLE if oci_candidate else TARGET_TABLE
        self.index = OCI_TARGET_INDEX if oci_candidate else INDEX
        self.columns = OCI_TARGET_COLUMNS if oci_candidate else ()
        self.schema = "fullnet" if self.postgres else OWNER

    def user(self, role):
        return {"admin": "postgres", "owner": OWNER, "api": "fullnet_api", "worker": "fullnet_worker"}[role]

    def connection(self, role):
        user, password = self.user(role), self.passwords[role]
        if self.postgres:
            return (f"Host={self.container};Database={DATABASE};Username={user};Password={password};"
                    f"SSL Mode=Disable;Search Path={self.schema};Application Name=upgrade-{role}")
        return f"Data Source={self.container}:1521/FREEPDB1;User Id={user};Password={password}"

    def query(self, role, sql, reject=None):
        probe = "capture"
        if self.postgres:
            command = client_command(probe, "psql", "-XqAt", "-v", "ON_ERROR_STOP=1", "-h", "127.0.0.1",
                                     "-U", self.user(role), "-d", DATABASE)
            output = self.run("exec", "-i", "-e", "PGPASSWORD=" + self.passwords[role], self.container,
                              *command, input_text=sql + "\n", timeout=25)
        else:
            user = self.user(role)
            setup = ("alter session set container=FREEPDB1;" if role == "admin"
                     else f'connect {user}/"{self.passwords[role]}"@localhost:1521/FREEPDB1')
            command = client_command(probe, "sqlplus", "-L", "-s", "/ as sysdba" if role == "admin" else "/nolog")
            output = self.run("exec", "-i", self.container, *command, timeout=30, input_text=(
                "whenever sqlerror exit failure rollback\nwhenever oserror exit failure\n"
                "set heading off feedback off pagesize 0 linesize 32767 trimout on verify off echo off define off\n"
                + setup + "\n" + sql + "\nexit\n"))
            if not reject and re.search(r"(?m)^SP2-\d+", output):
                raise RuntimeError("oracle_fixture_statement_invalid")
        text, _, status = output.rpartition("\n")
        if reject:
            if not re.fullmatch(r"probe_exit=[1-9][0-9]*", status) or not re.search(reject, text, re.IGNORECASE):
                code = re.search(r"(?:ORA|SP2)-\d+", text)
                raise RuntimeError("runtime_permission_rejection_not_verified_" + role + "_" + sql.split()[0].lower()
                                   + ("_" + code.group() if code else ""))
        elif status != "probe_exit=0":
            code = re.search(r"(?:ORA|SP2)-\d+|permission denied|syntax error", text)
            raise RuntimeError("upgrade_sql_" + role + "_" + (code.group().replace(" ", "_") if code else "failed"))
        return text.strip()

    def prepare_accounts(self):
        if self.postgres:
            users = [f"CREATE ROLE {self.user(role)} LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION "
                     f"NOBYPASSRLS PASSWORD '{self.passwords[role]}';" for role in ("owner", "api", "worker")]
            settings = [f"ALTER ROLE {self.user(role)} IN DATABASE {DATABASE} SET search_path TO fullnet;"
                        for role in ("owner", "api", "worker")]
            self.query("admin", "\n".join(users + [
                f"REVOKE CONNECT, TEMP ON DATABASE {DATABASE} FROM PUBLIC;",
                f"GRANT CONNECT ON DATABASE {DATABASE} TO {OWNER}, fullnet_api, fullnet_worker;",
                "REVOKE CREATE ON SCHEMA public FROM PUBLIC;",
                f"CREATE SCHEMA fullnet AUTHORIZATION {OWNER};",
                "CREATE EXTENSION pgcrypto WITH SCHEMA fullnet;",
                "GRANT USAGE ON SCHEMA fullnet TO fullnet_api, fullnet_worker;",
            ] + settings))
        else:
            users = [f'CREATE USER {self.user(role)} IDENTIFIED BY "{self.passwords[role]}" DEFAULT TABLESPACE users;'
                     for role in ("owner", "api", "worker")]
            self.query("admin", "\n".join(users + [
                f"ALTER USER {OWNER} QUOTA 256M ON users;",
                f"GRANT CREATE SESSION, CREATE TABLE TO {OWNER};",
                # 基线播种持有会话级锁，运行账号不获得迁移所有者的系统包权限。
                f"GRANT EXECUTE ON SYS.DBMS_LOCK TO {OWNER};",
                "GRANT CREATE SESSION TO fullnet_api, fullnet_worker;",
            ]))

    def grant_runtime(self):
        tables = (self.query("owner", "SELECT tablename FROM pg_tables WHERE schemaname = 'fullnet';")
                  if self.postgres else self.query("owner", "SELECT lower(table_name) FROM user_tables;"))
        available = set(tables.splitlines())
        observed = {}
        for role, permissions in (
            ("api", {"SELECT": API_READ, "INSERT": API_INSERT, "UPDATE": API_UPDATE}),
            ("worker", {"SELECT": WORKER_READ, "UPDATE": WORKER_UPDATE, "DELETE": WORKER_DELETE}),
        ):
            grants = {}
            for privilege, allowed in permissions.items():
                for table in allowed & available:
                    grants.setdefault(table, []).append(privilege)
            commands = [f"GRANT {', '.join(grants[table])} ON {self.schema}.{table} TO {self.user(role)};"
                        for table in sorted(grants)]
            # PostgreSQL 的共享行锁需要至少一列 UPDATE 权限。只授予时间列，权威状态仍只读。
            lock_columns = {OWNERSHIP: "updatedatutc"} if self.postgres else {}
            if self.postgres and role == "worker":
                lock_columns.update({table: "createdatutc" for table in WORKER_DELETE})
            commands.extend(f"GRANT UPDATE ({column}) ON fullnet.{table} TO {self.user(role)};"
                            for table, column in sorted(lock_columns.items()))
            self.query("owner", "\n".join(commands))
            if not self.postgres:
                # 只在运行账号内建立已授权对象的同义词，避免连接使用所有者身份。
                synonyms = [f"CREATE OR REPLACE SYNONYM {self.user(role)}.{table} FOR {self.schema}.{table};"
                            for table in sorted(grants)]
                self.query("admin", "\n".join(synonyms))
            expected = {f"{privilege}:{table}" for table, privileges in grants.items() for privilege in privileges}
            statement = ("""
SELECT privilege_type || ':' || table_name FROM information_schema.role_table_grants
WHERE grantee=current_user AND table_schema='fullnet';
""" if self.postgres else f"""
SELECT privilege || ':' || lower(table_name) FROM user_tab_privs_recd WHERE owner='{OWNER.upper()}';
""")
            effective = set(self.query(role, statement).splitlines())
            if effective != expected:
                raise RuntimeError("runtime_object_grants_differ_" + role)
            for table, column in sorted(lock_columns.items()):
                privileges = self.query(role, f"""
SELECT column_name FROM information_schema.column_privileges
WHERE grantee=current_user AND table_schema='fullnet' AND table_name='{table}' AND privilege_type='UPDATE';
""")
                if privileges != column:
                    raise RuntimeError("runtime_ownership_lock_grant_differ_" + role)
                effective.add(f"UPDATE({column}):{table}")
            observed[role] = sorted(effective)
        return observed

    def verify_runtime_boundary(self):
        self.query("owner", "CREATE ROLE fullnet_upgrade_unexpected_role;",
                   r"permission denied" if self.postgres else r"ORA-01031")
        if not self.postgres:
            objects = self.query("owner", "SELECT COUNT(*) FROM user_tables WHERE table_name IN "
                                 "('FN_OUTBOX_MESSAGE', 'SCHEMAVERSIONS', 'FN_MESSAGING_STREAM_OWNERSHIP', "
                                 "'FN_IDENTITY_OIDC_SIGNING_KEY');")
            if objects != "4":
                raise RuntimeError("oracle_runtime_permission_targets_missing")
        for role in ("api", "worker"):
            denial = r"permission denied" if self.postgres else r"ORA-01031"
            # Oracle 新版也可能用对象级授权诊断返回缺少权限。
            hidden = r"permission denied" if self.postgres else r"ORA-00942|ORA-01031|ORA-41900"
            self.query(role, "CREATE TABLE fn_upgrade_ddl_probe (id integer);", denial)
            self.query(role, f"ALTER TABLE {self.schema}.fn_outbox_message ADD upgrade_ddl_probe integer;",
                       r"must be owner|permission denied" if self.postgres else hidden)
            self.query(role, f"UPDATE {self.schema}.schemaversions SET ScriptHash = ScriptHash WHERE 1=0;", hidden)
            self.query(role, f"UPDATE {self.schema}.{OWNERSHIP} SET CurrentOwner = CurrentOwner WHERE 1=0;", hidden)
            self.query(role, f"SELECT COUNT(*) FROM {self.schema}.fn_identity_oidc_signing_key;", hidden)

    def journal(self):
        return self.query("owner", "SELECT ScriptName || ':' || ScriptHash FROM schemaversions ORDER BY ScriptName;").splitlines()

    def arm_interruption(self):
        if self.postgres:
            self.query("admin", f"""
CREATE FUNCTION public.fullnet_upgrade_pause() RETURNS event_trigger LANGUAGE plpgsql AS $$
BEGIN
    IF EXISTS (SELECT 1 FROM pg_event_trigger_ddl_commands() d JOIN pg_class c ON c.oid = d.objid
               WHERE d.command_tag = 'CREATE INDEX' AND c.relname = '{self.index}') THEN
        PERFORM pg_sleep(20);
        RAISE EXCEPTION 'fullnet upgrade fixture interruption';
    END IF;
END;
$$;
CREATE EVENT TRIGGER fullnet_upgrade_pause ON ddl_command_end WHEN TAG IN ('CREATE INDEX')
    EXECUTE FUNCTION public.fullnet_upgrade_pause();
""")
        else:
            # 在表级进度写入处暂停，复现 DDL 已隐式提交、迁移断点尚未提交的窗口。
            probe = (f"SELECT COUNT(*) INTO target_exists FROM user_tab_columns WHERE "
                     f"table_name='{self.target_table.upper()}' AND column_name='{self.columns[0].upper()}';"
                     if self.columns else
                     f"SELECT COUNT(*) INTO target_exists FROM user_tables WHERE table_name='{self.target_table.upper()}';")
            self.query("admin", f"""
CREATE OR REPLACE TRIGGER {OWNER}.FULLNET_UPGRADE_PAUSE
BEFORE UPDATE OF StepNumber ON {OWNER}.fn_platform_migration_step FOR EACH ROW
WHEN (NEW.StepNumber = 1)
DECLARE
    target_exists NUMBER;
BEGIN
    {probe}
    IF target_exists = 1 THEN
        SYS.DBMS_SESSION.SLEEP(20);
        RAISE_APPLICATION_ERROR(-20071, 'fullnet upgrade fixture interruption');
    END IF;
END;
/
""")
            status = self.query("admin", f"SELECT status FROM dba_objects WHERE owner='{OWNER.upper()}' "
                                "AND object_name='FULLNET_UPGRADE_PAUSE' AND object_type='TRIGGER';")
            if status != "VALID":
                raise RuntimeError("oracle_upgrade_interruption_trigger_not_valid")

    def disarm_interruption(self):
        statement = ("DROP EVENT TRIGGER fullnet_upgrade_pause;" if self.postgres
                     else f"DROP TRIGGER {OWNER}.FULLNET_UPGRADE_PAUSE;")
        self.query("admin", statement)

    def arm_journal_interruption(self, script):
        # 在目标脚本记账前暂停，避免把中断位置绑死在某个索引或列名上。
        if not re.fullmatch(r"Full\.NET\.Migrations\.DbUp\.[A-Za-z0-9_.]+\.sql", script):
            raise RuntimeError("upgrade_interruption_script_invalid")
        if self.postgres:
            self.query("admin", f"""
CREATE FUNCTION public.fullnet_upgrade_journal_pause() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NEW.ScriptName = '{script}' THEN
        PERFORM pg_sleep(20);
        RAISE EXCEPTION 'fullnet upgrade fixture interruption';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER fullnet_upgrade_journal_pause BEFORE INSERT ON fullnet.schemaversions
    FOR EACH ROW EXECUTE FUNCTION public.fullnet_upgrade_journal_pause();
""")
        else:
            self.query("admin", f"""
CREATE TRIGGER {OWNER}.FULLNET_UPGRADE_JOURNAL_PAUSE
BEFORE INSERT ON {OWNER}.SchemaVersions FOR EACH ROW
WHEN (NEW.ScriptName = '{script}')
BEGIN
    SYS.DBMS_SESSION.SLEEP(20);
    RAISE_APPLICATION_ERROR(-20071, 'fullnet upgrade fixture interruption');
END;
/
""")
            status = self.query("admin", f"SELECT status FROM dba_objects WHERE owner='{OWNER.upper()}' "
                                "AND object_name='FULLNET_UPGRADE_JOURNAL_PAUSE' AND object_type='TRIGGER';")
            if status != "VALID":
                raise RuntimeError("oracle_upgrade_journal_trigger_not_valid")

    def disarm_journal_interruption(self):
        if self.postgres:
            self.query("admin", "DROP TRIGGER fullnet_upgrade_journal_pause ON fullnet.schemaversions;\n"
                       "DROP FUNCTION public.fullnet_upgrade_journal_pause();")
        else:
            self.query("admin", f"DROP TRIGGER {OWNER}.FULLNET_UPGRADE_JOURNAL_PAUSE;")

    def migration_checkpoint(self):
        if self.postgres:
            return None
        return self.query("owner", "SELECT ScriptHash || ':' || StepNumber FROM fn_platform_migration_step WHERE Id=1;")

    def paused(self):
        statement = (f"SELECT count(*) FROM pg_stat_activity WHERE usename='{OWNER}' AND wait_event='PgSleep';"
                     if self.postgres else f"SELECT count(*) FROM v$session WHERE username='{OWNER.upper()}' "
                     "AND state='WAITING' AND event='PL/SQL lock timer';")
        return self.query("admin", statement) == "1"

    def target_shape(self):
        """计数本次脚本建立的对象，Oracle 断点前只应有第一列提交。"""
        if self.columns:
            cols = "', '".join(self.columns)
            relation = (f"information_schema.columns WHERE table_schema='fullnet' AND table_name='{self.target_table}'"
                        if self.postgres else f"user_tab_columns WHERE table_name='{self.target_table.upper()}'")
            statement = f"SELECT count(*) FROM {relation} AND lower(column_name) IN ('{cols}');"
        else:
            statement = (f"SELECT count(*) FROM pg_tables WHERE schemaname='fullnet' AND tablename='{self.target_table}';"
                         if self.postgres else f"SELECT count(*) FROM user_tables WHERE table_name='{self.target_table.upper()}';")
        return int(self.query("owner", statement))

    def target_index_exists(self):
        statement = (f"SELECT count(*) FROM pg_indexes WHERE schemaname='fullnet' AND indexname='{self.index}';"
                     if self.postgres else f"SELECT count(*) FROM user_indexes WHERE index_name='{self.index.upper()}';")
        return self.query("owner", statement) == "1"

    def migration_progress(self):
        if self.postgres:
            return None
        return int(self.query("owner", "SELECT StepNumber FROM fn_platform_migration_step WHERE Id=1;"))
