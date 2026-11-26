#!/usr/bin/env python3
"""准备持久化密钥、业务账号与平台配置；重跑复用秘密，不清库、不播种。"""
import base64
import ipaddress
import json
import os
import pathlib
import re
import secrets
import subprocess
import sys

primary, secondary = sys.argv[1:3]
for address in [primary, secondary]:
    ipaddress.IPv4Address(address)
assert os.geteuid() == 0
os.umask(0o077)
namespace = "fullnet-production"
root = pathlib.Path("/etc/fullnet")
certificates = root / "certificates"
certificates.mkdir(exist_ok=True)
release = root / "release"
release.mkdir(exist_ok=True)
release_tag = sys.argv[3] if len(sys.argv) > 3 else json.loads((release / "common.json").read_text())["image"]["tag"]
assert re.fullmatch(r"[A-Za-z0-9][A-Za-z0-9_.-]{0,127}", release_tag)
secret_file = root / "secrets/application.json"


def run(command, **kwargs):
    return subprocess.run(command, check=True, capture_output=True, text=True, **kwargs).stdout


def mysql(sql):
    return run(["mysql", "--protocol=socket", "-uroot", "-NB"], input=sql).strip()


if secret_file.exists():
    settings = json.loads(secret_file.read_text())
else:
    # 已有账号而凭据档案丢失时停止，绝不随机改密破坏在用连接。
    assert mysql("SELECT COUNT(*) FROM mysql.user WHERE User IN ('fullnet_api','fullnet_worker','fullnet_migrator');") == "0"
    settings = {"database": {role: secrets.token_hex(32) for role in ["api", "worker", "migrator"]},
                "s3AccessKey": secrets.token_hex(10), "s3SecretKey": secrets.token_hex(32),
                "s3AdminKey": secrets.token_hex(10), "s3AdminSecret": secrets.token_hex(32),
                "dataProtectionPassword": secrets.token_hex(24), "bootstrapUsername": "fullnet-admin",
                "bootstrapPassword": "Fn!" + secrets.token_urlsafe(30)}
    secret_file.write_text(json.dumps(settings, indent=2))

# CREATE IF NOT EXISTS 只补齐不存在的库与账号，不替换密码、迁移账本、业务记录。
mysql("CREATE DATABASE IF NOT EXISTS fullnet CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci;")
for role, password in settings["database"].items():
    for host in [primary, secondary, "10.42.0.0/16"]:
        account = f"'fullnet_{role}'@'{host}'"
        mysql(f"CREATE USER IF NOT EXISTS {account} IDENTIFIED BY '{password}' REQUIRE SSL;")
        permissions = "ALL PRIVILEGES" if role == "migrator" else "SELECT,INSERT,UPDATE,DELETE,EXECUTE,CREATE TEMPORARY TABLES"
        mysql(f"GRANT {permissions} ON fullnet.* TO {account};")

ca_key = root / "secrets/application-ca.key"
ca = certificates / "application-ca.pem"
if not ca.exists():
    assert not ca_key.exists()
    run(["openssl", "req", "-x509", "-newkey", "rsa:3072", "-nodes", "-days", "3650", "-subj", "/CN=FullNET-Internal-CA",
         "-keyout", str(ca_key), "-out", str(ca)])
for name, address in [("web", primary), ("object", secondary)]:
    key, certificate = certificates / f"{name}.key", certificates / f"{name}.pem"
    if not certificate.exists():
        assert not key.exists()
        request = certificates / f"{name}.csr"
        extensions = certificates / f"{name}.extensions"
        extensions.write_text(f"subjectAltName=IP:{address},DNS:ubuntu-24-0{1 if name=='web' else 2}\nextendedKeyUsage=serverAuth\n")
        run(["openssl", "req", "-newkey", "rsa:3072", "-nodes", "-subj", f"/CN=FullNET-{name}", "-keyout", str(key), "-out", str(request)])
        run(["openssl", "x509", "-req", "-in", str(request), "-CA", str(ca), "-CAkey", str(ca_key), "-CAcreateserial",
             "-days", "825", "-extfile", str(extensions), "-out", str(certificate)])
dp = certificates / "data-protection.pfx"
if not dp.exists():
    run(["openssl", "req", "-x509", "-newkey", "rsa:3072", "-nodes", "-days", "1825", "-subj", "/CN=FullNET-DataProtection",
         "-keyout", str(certificates / "dp.key"), "-out", str(certificates / "dp.pem")])
    run(["openssl", "pkcs12", "-export", "-out", str(dp), "-inkey", str(certificates / "dp.key"), "-in", str(certificates / "dp.pem"), "-passout", "stdin"], input=settings["dataProtectionPassword"])
signing = root / "secrets/identity-signing.pem"
if not signing.exists():
    run(["openssl", "genpkey", "-algorithm", "RSA", "-pkeyopt", "rsa_keygen_bits:3072", "-out", str(signing)])
public_signing = run(["openssl", "pkey", "-in", str(signing), "-pubout"])


def apply(resource):
    run(["k3s", "kubectl", "apply", "--server-side", "--field-manager=fullnet-deployment", "-f", "-"], input=json.dumps(resource))


def object_resource(kind, name, data):
    resource = {"apiVersion": "v1", "kind": kind, "metadata": {"name": name, "namespace": namespace}}
    resource["data"] = {key: base64.b64encode(value.encode() if isinstance(value, str) else value).decode() for key, value in data.items()} if kind == "Secret" else data
    apply(resource)


apply({"apiVersion": "v1", "kind": "Namespace", "metadata": {"name": namespace}})
bundle = ca.read_text() + pathlib.Path("/etc/mysql/fullnet-tls/ca.pem").read_text()
object_resource("ConfigMap", "fullnet-certificate-authorities", {"ca.pem": bundle, "mysql.pem": pathlib.Path("/etc/mysql/fullnet-tls/ca.pem").read_text()})
object_resource("Secret", "fullnet-dp-cert", {"certificate.pfx": dp.read_bytes(), "password": settings["dataProtectionPassword"]})
for role in ["api", "worker", "migrator"]:
    maximum_pool = 20 if role == "api" else 10
    connection = f"Server={primary};Database=fullnet;User ID=fullnet_{role};Password={settings['database'][role]};SslMode=VerifyFull;SslCa=/var/fullnet/certificates/mysql.pem;MaximumPoolSize={maximum_pool};GuidFormat=Binary16;AllowUserVariables=true"
    object_resource("Secret", f"fullnet-db-{role}", {"connectionString": connection})

cache = dict(line.split("=", 1) for line in (root / "secrets/redis.env").read_text().splitlines())
realtime = (root / "secrets/realtime-redis-password").read_text().strip()
object_resource("Secret", "fullnet-cache-redis", {"connectionString": f"{primary}:6379,user=fullnet,password={cache['REDIS_APP_PASSWORD']},abortConnect=false"})
object_resource("Secret", "fullnet-realtime-redis", {"connectionString": f"{secondary}:6379,user=fullnet,password={realtime},abortConnect=false"})
runtime_secret = {"Identity__ActiveKeyId": "initial-production", "Identity__SigningKeys__initial-production__PrivateKeyPem": signing.read_text(),
                  "Identity__SigningKeys__initial-production__PublicKeyPem": public_signing,
                  "Files__S3__AccessKeyId": settings["s3AccessKey"], "Files__S3__SecretAccessKey": settings["s3SecretKey"]}
object_resource("Secret", "fullnet-runtime-api", runtime_secret)
object_resource("Secret", "fullnet-runtime-worker", {key: value for key, value in runtime_secret.items() if key.startswith("Files__")})
object_resource("Secret", "fullnet-bootstrap", {"Identity__Bootstrap__Username": settings["bootstrapUsername"], "Identity__Bootstrap__Password": settings["bootstrapPassword"]})
configuration = {"Identity__AllowedOrigins__0": f"https://{primary}", "Identity__RequireSecureCookies": "true",
                 "Tenancy__HostDomains__0": primary, "Tenancy__HostDomains__1": "ubuntu-24-01",
                 "Identity__AllowDevelopmentEphemeralSigningKey": "false", "Identity__EnableTotpStrongReauthentication": "true",
                 "Identity__Oidc__Enable": "false", "AllowedHosts": "*",
                 "TrustedProxy__Enabled": "true", "TrustedProxy__ForwardLimit": "1", "TrustedProxy__KnownProxies__0": primary,
                 "Files__Storage__DefaultProviderKey": "s3", "Files__S3__EndpointMode": "Custom", "Files__S3__ServiceUrl": f"https://{secondary}:8334",
                 "Files__S3__Region": "us-east-1", "Files__S3__ForcePathStyle": "true", "Files__S3__BucketName": "fullnet-files",
                 "Files__Local__RootPath": "/tmp/unused-local-files", "SSL_CERT_FILE": "/var/fullnet/certificates/ca.pem"}
object_resource("ConfigMap", "fullnet-runtime", configuration)
subprocess.run(["python3", "/usr/local/lib/fullnet/Configure-GatewayTrust.py", primary], check=True)

# 同一主节点上的 Pod 也通过 NFS 挂载共享卷，导出必须同时允许本机与另一节点。
pathlib.Path("/etc/exports.d/fullnet.exports").write_text(
    f"/srv/fullnet/data-protection {primary}(rw,sync,root_squash,no_subtree_check) {secondary}(rw,sync,root_squash,no_subtree_check)\n")
run(["exportfs", "-ra"])

# 独立 PV/PVC 使用 Retain，Helm 不拥有底层数据生命周期。
for suffix, path in [("data-protection", "/srv/fullnet/data-protection")]:
    name = "fullnet-" + suffix
    apply({"apiVersion": "v1", "kind": "PersistentVolume", "metadata": {"name": name}, "spec": {"capacity": {"storage": "1Gi"},
           "accessModes": ["ReadWriteMany"], "persistentVolumeReclaimPolicy": "Retain", "storageClassName": "", "mountOptions": ["vers=4.2", "hard"],
           "nfs": {"server": primary, "path": path}, "claimRef": {"namespace": namespace, "name": name}}})
    apply({"apiVersion": "v1", "kind": "PersistentVolumeClaim", "metadata": {"name": name, "namespace": namespace},
           "spec": {"accessModes": ["ReadWriteMany"], "storageClassName": "", "volumeName": name, "resources": {"requests": {"storage": "1Gi"}}}})

common = {"database": {"provider": "MySql"}, "dataProtection": {"existingClaimName": "fullnet-data-protection"},
          "image": {"tag": release_tag, "pullPolicy": "Never"},
          "runtime": {"configMapName": "fullnet-runtime", "volumes": [{"name": "certificate-authorities", "configMap": {"name": "fullnet-certificate-authorities"}}],
                      "volumeMounts": [{"name": "certificate-authorities", "mountPath": "/var/fullnet/certificates", "readOnly": True}]},
          "databaseConnectionBudget": {"total": 100, "apiMaxPoolSize": 20, "workerMaxPoolSize": 10, "migrationReserve": 10, "apiPermitLimit": 17, "workerPermitLimit": 7},
          "edgeProtection": {"declared": True, "provider": "APIGateway", "globalRateLimitPerSecond": 100, "globalBurst": 200, "globalConcurrentConnections": 200,
                             "unavailablePolicy": "fail-closed", "serviceName": "fullnet-internal-edge"},
          "applicationRateLimiting": {"globalApiPermitLimitPerMinutePerReplica": 1200},
          "api": {"replicaCount": 2, "hpa": {"enabled": False, "minReplicas": 2, "maxReplicas": 2}, "pdb": {"minAvailable": 1}, "ingress": {"enabled": False},
                  "topologySpreadConstraints": {"topologyKey": "kubernetes.io/hostname", "whenUnsatisfiable": "DoNotSchedule"},
                  "resources": {"requests": {"cpu": "250m", "memory": "512Mi"}, "limits": {"cpu": "1", "memory": "1536Mi"}}},
          "worker": {"replicaCount": 2, "hpa": {"enabled": False, "minReplicas": 2, "maxReplicas": 2},
                     "topologySpreadConstraints": {"topologyKey": "kubernetes.io/hostname", "whenUnsatisfiable": "DoNotSchedule"},
                     "resources": {"requests": {"cpu": "150m", "memory": "256Mi"}, "limits": {"cpu": "1", "memory": "1Gi"}}}}
(release / "common.json").write_text(json.dumps(common, indent=2))
for role in ["api", "worker", "migrator"]:
    values = {"roles": {"api": role == "api", "worker": role == "worker", "migrator": role == "migrator"},
              "database": {"connectionSecretName": f"fullnet-db-{role}"},
              "runtime": {"secretName": f"fullnet-runtime-{role}" if role != "migrator" else ""}}
    (release / f"{role}.json").write_text(json.dumps(values))

object_configuration = {"identities": [
    {"name": "administrator", "credentials": [{"accessKey": settings["s3AdminKey"], "secretKey": settings["s3AdminSecret"]}], "actions": ["Admin", "Read", "Write", "List", "Tagging"]},
    {"name": "fullnet", "credentials": [{"accessKey": settings["s3AccessKey"], "secretKey": settings["s3SecretKey"]}], "actions": ["Read:fullnet-files", "Write:fullnet-files", "List:fullnet-files", "Tagging:fullnet-files"]}]}
(root / "secrets/object-storage.json").write_text(json.dumps(object_configuration))
print("业务库与权限已补齐，现有密钥和账号数据保留；本脚本不执行迁移或播种。")
