#!/usr/bin/env python3
"""Verify an already-published native executable and real SQLite initialization."""
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile

executable = str(Path(sys.argv[1]).resolve())
with tempfile.TemporaryDirectory(prefix="volvo-smoke-") as directory:
    directory = Path(directory).resolve()
    env = {k: v for k, v in os.environ.items() if not k.startswith(("VOLVO_", "DOTNET_"))}
    env.update(VOLVO_DATA_DIR=str(Path(directory) / "data"),
               XDG_CONFIG_HOME=str(Path(directory) / "config"),
               DOTNET_BUNDLE_EXTRACT_BASE_DIR=str(Path(directory) / "extract"))
    for args in (["--version"], ["auth", "status", "--json"], ["auth", "logout", "--json"]):
        result = subprocess.run([executable, *args], env=env, text=True, capture_output=True, check=True, timeout=30)
        assert not result.stderr, result.stderr
        if "--json" in args:
            assert json.loads(result.stdout)["data"]["state"] == "signed_out"
    for args, code in (
        (["auth", "login", "--manual", "--json"], "authorization_required"),
        (["auth", "refresh", "--json"], "login_required"),
        (["vehicles", "--json"], "login_required"),
        (["battery", "--vin", "YV1TEST1234567890", "--json"], "login_required"),
        (["location", "--vin", "YV1TEST1234567890", "--json"], "login_required"),
    ):
        result = subprocess.run([executable, *args], env=env, text=True, capture_output=True, check=False, timeout=30)
        assert result.returncode == 3, (args, result.returncode, result.stdout, result.stderr)
        assert not result.stderr, result.stderr
        assert json.loads(result.stdout)["error"]["code"] == code
    database = Path(env["VOLVO_DATA_DIR"]) / "volvo.db"
    assert database.read_bytes().startswith(b"SQLite format 3\x00")
