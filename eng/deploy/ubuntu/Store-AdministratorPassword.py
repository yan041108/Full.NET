#!/usr/bin/env python3
"""首次强制改密成功后封存运维凭据；不写数据库，也不改变 Bootstrap Seed Secret。"""
import json
import os
import pathlib
import sys

assert os.geteuid() == 0
value = json.load(sys.stdin)
assert isinstance(value, str) and len(value) >= 24 and value.startswith("Fn!")
path = pathlib.Path("/etc/fullnet/secrets/application.json")
data = json.loads(path.read_text())
data["administratorPassword"] = value
temporary = path.with_suffix(".next")
with temporary.open("x") as stream:
    os.chmod(temporary, 0o600)
    json.dump(data, stream, indent=2)
temporary.replace(path)
