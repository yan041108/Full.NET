"""在本轮独占数据库中启用 TLS 监听，并生成应用连接描述符。"""
import base64
import hashlib
import os
import subprocess
import urllib.request


ORACLE_TLS_DIRECTORY = "/tmp/fullnet-candidate-tls"
ORACLE_PKI = "https://repo.maven.apache.org/maven2/com/oracle/database/security/oraclepki/23.26.4.0.0/oraclepki-23.26.4.0.0.jar"
ORACLE_PKI_SHA256 = "d84b0dbb6880b1eef71f9271ce245b76e4d1df36baa72daf10f1bf1d490c8ae4"
ORACLE_JAVA = "registry.access.redhat.com/ubi8/openjdk-21-runtime@sha256:1fed4f19e324f0dbd02405bb6f14ca9e4ec1c219c8ea083b2d84fb8185cd8493"


def install_postgresql(run, database, pki):
    """先完成空库初始化，再要求所有应用 TCP 会话使用 TLS。"""
    files = {
        "server.crt": (pki / "server.crt").read_text(),
        "server.key": (pki / "server.key").read_text(),
        "candidate-ca.crt": (pki / "ca.crt").read_text(),
        "pg_hba.conf": "local all all trust\nhostssl all all all scram-sha-256\nhostnossl all all all reject\n",
    }
    for filename, contents in files.items():
        run("exec", "-i", "-u", "postgres", database, "sh", "-ec",
            'umask 077; cat > "$PGDATA/$1"', "candidate", filename, input_text=contents)
    run("exec", "-u", "postgres", database, "psql", "-XqAt", "-v", "ON_ERROR_STOP=1",
        "-U", "fullnet_candidate", "-d", "fullnet_candidate", "-c", "ALTER SYSTEM SET ssl = on")
    run("restart", "--time", "5", database, timeout=90)


def oracle_address(host, pdb, expected_name=None):
    """TCPS 连接固定证书主题，错误身份对照只改变预期主题。"""
    return (f"(DESCRIPTION=(ADDRESS=(PROTOCOL=TCPS)(HOST={host})(PORT=2484))(CONNECT_DATA=(SERVICE_NAME={pdb}))"
            f"(SECURITY=(SSL_SERVER_DN_MATCH=YES)(SSL_SERVER_CERT_DN=CN={expected_name or host})))")


def install_oracle(run, database, pki, password, admin_query, wallet_container, network):
    """只对本轮 Oracle 监听器开放 TCPS，环回 TCP 仅用于本地 PDB 注册。"""
    try:
        wallet = subprocess.check_output([
            "openssl", "pkcs12", "-export", "-inkey", str(pki / "server.key"),
            "-in", str(pki / "server.crt"), "-certfile", str(pki / "ca.crt"), "-passout", "stdin",
        ], input=(password + "\n").encode(), stderr=subprocess.PIPE, timeout=30)
    except subprocess.SubprocessError:
        raise RuntimeError("candidate_oracle_wallet_export_failed") from None

    directory = ORACLE_TLS_DIRECTORY
    assets = pki.parent
    tools = assets / "oracle-tools"
    tools.mkdir(mode=0o700)
    try:
        staged_jar = assets.parent / "oraclepki.jar"
        # 隔离执行机可预置同一工具包，两种来源都先核对固定摘要。
        with (staged_jar.open("rb") if staged_jar.exists() else urllib.request.urlopen(ORACLE_PKI, timeout=30)) as response:
            pki_jar = response.read(1024 * 1024)
    except OSError:
        raise RuntimeError("candidate_oracle_pki_unavailable") from None
    if hashlib.sha256(pki_jar).hexdigest() != ORACLE_PKI_SHA256:
        raise RuntimeError("candidate_oracle_pki_digest_mismatch")
    (tools / "oraclepki.jar").write_bytes(pki_jar)
    (tools / "server.p12").write_bytes(wallet)
    (tools / "ca.crt").write_bytes((pki / "ca.crt").read_bytes())
    try:
        run("image", "inspect", ORACLE_JAVA)
    except RuntimeError:
        run("pull", ORACLE_JAVA, timeout=240)
    try:
        run("run", "--rm", "-i", "--name", wallet_container, "--label", "fullnet.candidate-startup=" + network,
            "--network", "none", "--memory", "512m", "--cpus", "1", "--user", f"{os.getuid()}:{os.getgid()}",
            "--mount", "type=bind,source=" + str(tools) + ",target=/wallet", "--entrypoint", "sh", ORACLE_JAVA, "-ec", r'''
umask 077
IFS= read -r password
cd /wallet
mkdir server client
orapki() { java -cp oraclepki.jar oracle.security.pki.textui.OraclePKITextUI "$@"; }
orapki wallet create -wallet server -pwd "$password" -auto_login
orapki wallet import_pkcs12 -wallet server -pwd "$password" -pkcs12file server.p12 -pkcs12pwd "$password"
orapki wallet create -wallet client -pwd "$password" -auto_login
orapki wallet add -wallet client -pwd "$password" -trusted_cert -cert ca.crt
''', input_text=password + "\n", timeout=90)
    except RuntimeError:
        raise RuntimeError("candidate_oracle_wallet_creation_failed") from None
    for subdirectory, file in (("server", "ewallet.p12"), ("server", "cwallet.sso"), ("client", "cwallet.sso")):
        run("exec", "-i", database, "sh", "-ec", 'umask 077; mkdir -p "$1/$2"; base64 -d > "$1/$2/$3"',
            "candidate", directory, subdirectory, file,
            input_text=base64.b64encode((tools / subdirectory / file).read_bytes()).decode())
    location = f"WALLET_LOCATION=(SOURCE=(METHOD=FILE)(METHOD_DATA=(DIRECTORY={directory}/server)))\n"
    listener = (
        "LISTENER=(DESCRIPTION_LIST=(DESCRIPTION=(ADDRESS=(PROTOCOL=TCP)(HOST=127.0.0.1)(PORT=1521))"
        "(ADDRESS=(PROTOCOL=TCPS)(HOST=0.0.0.0)(PORT=2484))))\n"
        + location + "SSL_CLIENT_AUTHENTICATION=FALSE\n"
    )
    for filename, contents in {
        "listener.ora": listener,
        "sqlnet.ora": location + "SSL_CLIENT_AUTHENTICATION=FALSE\n",
        "client-net/sqlnet.ora": location.replace("/server)", "/client)") + "SSL_CLIENT_AUTHENTICATION=FALSE\n",
    }.items():
        run("exec", "-i", database, "sh", "-ec",
            'umask 077; mkdir -p "$1/client-net"; cat > "$1/$2"', "candidate", directory, filename,
            input_text=contents)
    run("exec", database, "sh", "-ec", r'''
p=$1
lsnrctl stop
cp "$p/listener.ora" "$p/sqlnet.ora" "$ORACLE_HOME/network/admin/"
lsnrctl start
''', "candidate", directory, timeout=120)
    admin_query("alter system set local_listener='(ADDRESS=(PROTOCOL=TCP)(HOST=127.0.0.1)(PORT=1521))' scope=memory;\n"
                "alter system register;", cdb=True)
    client_wallet = assets / "host" / "cwallet.sso"
    client_wallet.write_bytes((tools / "client" / "cwallet.sso").read_bytes())
    client_wallet.chmod(0o444)
