#!/usr/bin/env python3
"""Unix PTY regression: secrets must not echo, including input pasted at the first prompt."""
import os
from pathlib import Path
import pty
import select
import signal
import subprocess
import sys
import tempfile
import termios
import time


def check(executable, cancel):
    with tempfile.TemporaryDirectory(prefix="volvo-terminal-") as directory:
        master, slave = pty.openpty()
        original = termios.tcgetattr(slave)
        env = {key: value for key, value in os.environ.items() if not key.startswith("VOLVO_")}
        env["VOLVO_DATA_DIR"] = str(Path(directory) / "data")
        env["XDG_CONFIG_HOME"] = str(Path(directory) / "config")
        command = ["dotnet", executable] if executable.endswith(".dll") else [executable]
        process = subprocess.Popen(
            [*command, "auth", "login", "--manual"],
            stdin=slave, stdout=slave, stderr=slave, env=env,
        )
        output = bytearray()

        def wait_for(needle):
            deadline = time.monotonic() + 10
            while needle not in output and time.monotonic() < deadline:
                if select.select([master], [], [], 0.1)[0]:
                    output.extend(os.read(master, 65536))
            assert needle in output, "Expected hidden prompt was not displayed."
            assert not termios.tcgetattr(slave)[3] & termios.ECHO, "Echo enabled at prompt."

        try:
            wait_for(b"Volvo client ID: ")
            os.write(master, b"FAKE-CLIENT-HIDDEN\r")
            wait_for(b"Volvo client secret: ")
            os.write(master, b"FAKE-SECRET-HIDDEN")
            time.sleep(0.1)
            if cancel == "escape":
                os.write(master, b"\x1b")
            else:
                process.send_signal(signal.SIGINT)
            process.wait(timeout=10)
            while select.select([master], [], [], 0.1)[0]:
                output.extend(os.read(master, 65536))
            assert b"FAKE-CLIENT-HIDDEN" not in output, "Client ID was echoed."
            assert b"FAKE-SECRET-HIDDEN" not in output, "Secret was echoed."
            assert process.returncode == 1, "Cancellation should return operational failure."
            assert termios.tcgetattr(slave)[3] & termios.ECHO == original[3] & termios.ECHO, "Echo not restored."
            assert not (Path(env["VOLVO_DATA_DIR"]) / "volvo.db").exists(), "Cancelled input persisted state."
        finally:
            if process.poll() is None:
                process.kill()
                process.wait()
            os.close(slave)
            os.close(master)


if __name__ == "__main__":
    executable = str(Path(sys.argv[1]).resolve())
    for cancel in ("escape", "signal"):
        check(executable, cancel)
    print("PTY hidden input and terminal restoration passed (Escape and Ctrl+C).")
