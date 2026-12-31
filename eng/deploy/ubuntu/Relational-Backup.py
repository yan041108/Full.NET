#!/usr/bin/env python3
"""生成原生数据库备份，并在发布前核对真实迁移连接和归档。"""
import argparse
import base64
from contextlib import contextmanager
from datetime import datetime, timezone
import hashlib
import json
import os
from pathlib import Path
import re
import runpy
import secrets
import select
import stat
import subprocess
import sys


HERE = Path(__file__).resolve().parent
PROVIDERS = {"PostgreSql": ("postgresql", "pg_dump", "database.dump"),
             "Oracle": ("oracle", "datapump", "database.dmp")}
TARGET_KEYS = {"cluster", "database", "databaseId", "schema", "schemaId"}


class BackupError(Exception):
    pass


def require(condition, code):
    if not condition:
        raise BackupError(code)


def private_directory(path):
    info = path.lstat()
    require(stat.S_ISDIR(info.st_mode) and info.st_uid == 0 and not info.st_mode & 0o077,
            "backup_directory_not_private")


@contextmanager
def open_file(path, private=True, limit=None):
    fd = os.open(path, os.O_RDONLY | os.O_NOFOLLOW | os.O_NONBLOCK)
    with os.fdopen(fd, "rb") as stream:
        info = os.fstat(stream.fileno())
        require(stat.S_ISREG(info.st_mode) and info.st_nlink == 1 and info.st_size > 0
                and (limit is None or info.st_size <= limit), "backup_file_invalid")
        require(not private or info.st_uid == 0 and not info.st_mode & 0o077, "backup_file_not_private")
        yield stream
        after = os.fstat(stream.fileno())
        require((info.st_size, info.st_mtime_ns, info.st_ctime_ns) ==
                (after.st_size, after.st_mtime_ns, after.st_ctime_ns), "backup_file_changed")


def fingerprint(stream, copy=None):
    digest = hashlib.sha256()
    size = 0
    for block in iter(lambda: stream.read(1024 * 1024), b""):
        digest.update(block)
        if copy is not None:
            copy.write(block)
        size += len(block)
    require(size > 0, "backup_archive_empty")
    return {"bytes": size, "sha256": "sha256:" + digest.hexdigest()}


def target_identity(value):
    require(isinstance(value, dict) and set(value) == TARGET_KEYS and all(
        isinstance(item, str) and 0 < len(item) <= 256 and not any(ord(char) < 32 for char in item)
        for item in value.values()), "backup_target_identity_invalid")
    return value


def command(args, *, data=None, timeout=30, env=None):
    result = subprocess.run(args, input=data, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL,
                            timeout=timeout, env=env, check=False)
    require(result.returncode == 0, "backup_tool_failed")
    return result.stdout


def identity_sql(provider):
    return (HERE / f"relational-backup-{PROVIDERS[provider][0]}.sql").read_text(encoding="utf-8").strip()


def postgres_export(archive):
    # 让 pg_dump 复用已导出快照，避免查询库身份和转储分别落在不同目标。
    pg_env = dict(os.environ, PGCONNECT_TIMEOUT="10", PGTARGETSESSIONATTRS="primary")
    with subprocess.Popen(["psql", "-XqAtw", "-v", "ON_ERROR_STOP=1"], stdin=subprocess.PIPE,
                          stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, env=pg_env) as session:
        try:
            query = f"BEGIN ISOLATION LEVEL REPEATABLE READ READ ONLY;\nSELECT json_build_object('target', ({identity_sql('PostgreSql')})::json, 'snapshot', pg_export_snapshot());\n"
            session.stdin.write(query.encode())
            session.stdin.flush()
            require(select.select([session.stdout], [], [], 30)[0], "backup_snapshot_unavailable")
            result = json.loads(session.stdout.readline(16385))
            target = target_identity(result.get("target"))
            snapshot = result.get("snapshot")
            require(isinstance(snapshot, str) and re.fullmatch(r"[0-9A-Fa-f]+-[0-9A-Fa-f]+-[0-9]+", snapshot),
                    "backup_snapshot_invalid")
            command(["pg_dump", "--no-password", "--format=custom", "--snapshot=" + snapshot, "--file=" + str(archive)],
                    timeout=1800, env=pg_env)
            command(["pg_restore", "--list", str(archive)])
        finally:
            session.stdin.close()
            try:
                session.wait(timeout=5)
            except subprocess.TimeoutExpired:
                session.kill()
                session.wait()
    return target


def oracle_export(archive, directory, login_file):
    require(directory and re.fullmatch(r"[A-Z][A-Z0-9_]{0,127}", directory) and login_file,
            "backup_oracle_configuration_required")
    with open_file(login_file, limit=4096) as stream:
        login = stream.read(4097).decode("utf-8").strip()
    require(login and not any(ord(char) < 32 for char in login), "backup_oracle_login_invalid")
    token = secrets.token_hex(12).upper()
    filename = f"fullnet-{token.lower()}.dmp"
    # 在同一个 PDB 会话读取身份、设置快照 SCN 并执行 Data Pump，不另连服务名。
    sql = f"""
whenever oserror exit failure
whenever sqlerror exit failure rollback
set define off echo off feedback off verify off heading off pagesize 0 linesize 32767 trimout on
connect {login}
select 'FULLNET_TARGET=' || ({identity_sql('Oracle')}) from dual;
declare
    target varchar2(4000);
    owner varchar2(128) := sys_context('userenv', 'session_user');
    handle number;
    state varchar2(30);
    status ku$_status;
begin
    select ({identity_sql('Oracle')}) into target from dual;
    if target is null or owner <> sys_context('userenv', 'current_schema') then
        raise_application_error(-20001, 'Backup target unavailable');
    end if;
    handle := dbms_datapump.open('EXPORT', 'SCHEMA', job_name => 'FN{token}');
    dbms_datapump.add_file(handle, '{filename}', '{directory}');
    dbms_datapump.metadata_filter(handle, 'SCHEMA_EXPR', '= ' || dbms_assert.enquote_literal(owner));
    dbms_datapump.set_parameter(handle, 'FLASHBACK_SCN', dbms_flashback.get_system_change_number);
    dbms_datapump.start_job(handle);
    loop
        dbms_datapump.get_status(handle, dbms_datapump.ku$_status_job_status + dbms_datapump.ku$_status_job_error,
                                 10, state, status);
        if bitand(status.mask, dbms_datapump.ku$_status_job_error) <> 0 then
            raise_application_error(-20002, 'Data Pump reported an error');
        end if;
        exit when state in ('COMPLETED', 'STOPPED');
    end loop;
    if state <> 'COMPLETED' then raise_application_error(-20003, 'Data Pump did not complete'); end if;
exception when others then
    if handle is not null then
        begin dbms_datapump.stop_job(handle, 1, 0); exception when others then null; end;
    end if;
    raise;
end;
/
select 'FULLNET_DIRECTORY=' || directory_path from all_directories where directory_name = '{directory}';
exit success
"""
    result = command(["sqlplus", "-L", "-S", "/nolog"], data=sql.encode(), timeout=1800).decode()
    target = target_identity(json.loads(one_line(result, "FULLNET_TARGET=")))
    source = Path(one_line(result, "FULLNET_DIRECTORY="))
    require(source.is_absolute(), "backup_oracle_directory_invalid")
    dump = source / filename
    with open_file(dump, private=False) as stream, archive.open("xb") as output:
        fingerprint(stream, output)
    # 只清除本次 Data Pump 用随机文件名写出的中转副本。
    dump.unlink()
    return target


def one_line(text, prefix):
    values = [line[len(prefix):].strip() for line in text.splitlines() if line.startswith(prefix)]
    require(len(values) == 1, "backup_export_identity_missing")
    return values[0]


def create(args):
    private_directory(args.directory.parent)
    args.directory.mkdir(mode=0o700)
    _, tool, filename = PROVIDERS[args.provider]
    archive = args.directory / filename
    target = (postgres_export(archive) if args.provider == "PostgreSql"
              else oracle_export(archive, args.oracle_directory, args.oracle_login_file))
    with open_file(archive) as stream:
        digest = fingerprint(stream)
    receipt = {"schemaVersion": 1, "provider": args.provider, "tool": tool, "target": target,
               "archive": {"file": filename, **digest}, "completedAtUtc": datetime.now(timezone.utc).isoformat()}
    with (args.directory / "backup.json").open("x", encoding="utf-8") as output:
        json.dump(receipt, output, sort_keys=True)
        output.write("\n")
    return {"receipt": str(args.directory / "backup.json"), "archiveSha256": digest["sha256"]}


def verify(args):
    require(args.directory is not None, "relational_backup_required")
    private_directory(args.directory)
    gate = runpy.run_path(str(HERE / "Verify-RelationalRelease.py"))
    try:
        provider, _, body = gate["rendered_role"](args.rendered, "migrator")
        gate["one_match"](r'^ +- name: Database__ConnectionString[ \t]*$', body, "backup_secret_binding_invalid")
        binding = gate["one_match"](
            r'^(?P<indent> +)- name: Database__ConnectionString[ \t]*\n'
            r'(?P=indent)  valueFrom:[ \t]*\n(?P=indent)    secretKeyRef:[ \t]*\n'
            r'(?P=indent)      name: (?P<q1>["\']?)(?P<name>[a-z0-9][a-z0-9.-]*)(?P=q1)[ \t]*\n'
            r'(?P=indent)      key: (?P<q2>["\']?)(?P<key>[a-zA-Z0-9_.-]+)(?P=q2)[ \t]*$',
            body, "backup_secret_binding_invalid")
    except gate["evidence"]["EvidenceError"] as error:
        raise BackupError(str(error)) from None
    require(provider in PROVIDERS, "backup_provider_invalid")
    with open_file(args.directory / "backup.json", limit=65536) as stream:
        raw = stream.read(65537)
        try:
            receipt = gate["evidence"]["parse"](raw)
        except gate["evidence"]["EvidenceError"]:
            raise BackupError("backup_receipt_invalid") from None
    _, tool, filename = PROVIDERS[provider]
    require(type(receipt.get("schemaVersion")) is int and receipt["schemaVersion"] == 1
            and receipt.get("provider") == provider and receipt.get("tool") == tool, "backup_provider_mismatch")
    target = target_identity(receipt.get("target"))
    completed = datetime.fromisoformat(receipt["completedAtUtc"].replace("Z", "+00:00"))
    require(completed.utcoffset() == timezone.utc.utcoffset(None) and completed <= datetime.now(timezone.utc),
            "backup_receipt_time_invalid")
    with open_file(args.directory / filename) as stream:
        digest = fingerprint(stream)
    require(receipt.get("archive") == {"file": filename, **digest}, "backup_archive_digest_mismatch")
    secret_args = ["kubectl", "--namespace", "fullnet-production", "get", "secret", binding["name"], "-o", "json"]

    def read_secret():
        item = json.loads(command(secret_args))
        metadata = item["metadata"]
        require(metadata["name"] == binding["name"] and metadata["namespace"] == "fullnet-production"
                and metadata["uid"] and metadata["resourceVersion"], "backup_target_secret_invalid")
        connection = base64.b64decode(item["data"][binding["key"]], validate=True)
        require(0 < len(connection) <= 16384, "backup_target_secret_invalid")
        return metadata["uid"], metadata["resourceVersion"], connection

    secret = read_secret()
    live = target_identity(json.loads(command(["fullnet-relational-backup-probe", provider], data=secret[2])))
    require(live == target, "backup_target_mismatch")
    require(read_secret() == secret, "backup_target_secret_changed")
    return {"provider": provider, "targetSha256": "sha256:" + hashlib.sha256(
        json.dumps(live, separators=(",", ":"), sort_keys=True).encode()).hexdigest(),
        "archiveSha256": digest["sha256"], "receiptSha256": "sha256:" + hashlib.sha256(raw).hexdigest(),
        "completedAtUtc": receipt["completedAtUtc"]}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    modes = parser.add_subparsers(dest="mode", required=True)
    backup = modes.add_parser("create")
    backup.add_argument("provider", choices=PROVIDERS)
    backup.add_argument("directory", type=Path)
    backup.add_argument("--oracle-directory")
    backup.add_argument("--oracle-login-file", type=Path)
    gate = modes.add_parser("verify")
    gate.add_argument("--directory", type=Path)
    gate.add_argument("--rendered", type=Path, required=True)
    args = parser.parse_args()
    os.umask(0o077)
    try:
        require(os.geteuid() == 0, "backup_root_required")
        result = create(args) if args.mode == "create" else verify(args)
        print(json.dumps(result, separators=(",", ":"), sort_keys=True))
        return 0
    except FileNotFoundError:
        print("backup_input_missing", file=sys.stderr)
    except BackupError as error:
        print(str(error), file=sys.stderr)
    except (OSError, ValueError, KeyError, TypeError, AttributeError, subprocess.TimeoutExpired, RecursionError):
        print("backup_verification_failed", file=sys.stderr)
    return 1


if __name__ == "__main__":
    sys.exit(main())
