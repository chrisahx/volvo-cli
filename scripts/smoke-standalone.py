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
    env = dict(os.environ, VOLVO_DATA_DIR=str(Path(directory) / "data"))
    for args in (["--version"], ["auth", "status", "--json"], ["auth", "logout", "--json"]):
        result = subprocess.run([executable, *args], env=env, text=True, capture_output=True, check=True)
        assert not result.stderr, result.stderr
        if "--json" in args:
            assert json.loads(result.stdout)["data"]["state"] == "signed_out"
    database = Path(env["VOLVO_DATA_DIR"]) / "volvo.db"
    assert database.read_bytes().startswith(b"SQLite format 3\x00")
