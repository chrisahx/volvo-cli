import importlib.util
import json
import os
import runpy
import subprocess
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch
import xml.etree.ElementTree as ET

spec = importlib.util.spec_from_file_location("release", Path(__file__).resolve().parents[1] / "scripts/release.py")
release = importlib.util.module_from_spec(spec)
spec.loader.exec_module(release)


class ReleaseTests(unittest.TestCase):
    def test_standalone_publish_profile_is_available_in_checkout(self):
        profile = release.ROOT / "src/Volvo.Cli/Properties/PublishProfiles/Standalone.pubxml"
        self.assertTrue(profile.is_file(), "The standalone publish profile must be committed, not ignored.")
        properties = ET.parse(profile).getroot().find("PropertyGroup")
        for name in ("SelfContained", "PublishSingleFile", "IncludeNativeLibrariesForSelfExtract"):
            with self.subTest(property=name):
                self.assertEqual("true", properties.findtext(name))
        for name in ("PublishTrimmed", "PublishAot"):
            with self.subTest(property=name):
                self.assertEqual("false", properties.findtext(name))

    def test_separate_cli_and_core_tag_namespaces(self):
        self.assertEqual("1.2.3", release.release_version("v1.2.3"))
        self.assertEqual("1.2.3-rc.1", release.release_version("core-v1.2.3-rc.1", "core"))
        for tag in ("core-v1.2.3", "v01.2.3", "v1.2", "v1.2.3-01", "v1.2.3-rc..1", "v1.2.3/path"):
            with self.subTest(tag=tag), self.assertRaises(ValueError):
                release.release_version(tag)

    @unittest.skipIf(os.name == "nt", "Creating directory symlinks requires Windows privileges.")
    def test_smoke_scripts_canonicalize_linked_temporary_ancestors(self):
        for standalone in (False, True):
            with self.subTest(standalone=standalone), tempfile.TemporaryDirectory() as directory:
                root = Path(directory).resolve()
                target = root / "private"
                target.mkdir()
                alias = root / "linked"
                alias.symlink_to(target, target_is_directory=True)
                home = alias / "smoke"
                home.mkdir()
                executable = root / "volvo"

                def run(command, **kwargs):
                    env = kwargs["env"]
                    for key in ("VOLVO_DATA_DIR", "DOTNET_BUNDLE_EXTRACT_BASE_DIR"):
                        self.assertEqual(Path(env[key]).resolve(), Path(env[key]))
                        self.assertTrue(Path(env[key]).is_relative_to(target))
                    if "cwd" in kwargs:
                        self.assertEqual(target / "smoke", kwargs["cwd"])
                    args = command[1:]
                    code = 0
                    if args == ["--version"]:
                        output = "1.2.3\n"
                    elif args == ["--help"]:
                        output = "vehicles"
                    elif args[0] == "unlock":
                        code, output = 2, json.dumps({"error": {"code": "invalid_arguments"}})
                    elif args[:2] in (["auth", "status"], ["auth", "logout"]):
                        database = Path(env["VOLVO_DATA_DIR"]) / "volvo.db"
                        database.parent.mkdir(parents=True, exist_ok=True)
                        database.write_bytes(b"SQLite format 3\x00")
                        output = json.dumps({"data": {"state": "signed_out"}})
                    else:
                        error = "authorization_required" if args[:2] == ["auth", "login"] else "login_required"
                        code, output = 3, json.dumps({"error": {"code": error}})
                    return subprocess.CompletedProcess(command, code, output, "")

                with patch.object(tempfile, "TemporaryDirectory") as temporary, patch.object(
                    subprocess, "run", side_effect=run
                ) as process:
                    temporary.return_value.__enter__.return_value = str(home)
                    if standalone:
                        with patch("sys.argv", ["smoke-standalone.py", str(executable)]):
                            runpy.run_path(str(release.ROOT / "scripts/smoke-standalone.py"), run_name="__main__")
                    else:
                        release.smoke(executable, "1.2.3")
                    self.assertGreaterEqual(process.call_count, 4)

    def test_checksum_file_contains_only_artifacts(self):
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory)
            (path / "volvo.tar.gz").write_bytes(b"fixture")
            (path / "unrelated.txt").write_text("not shipped")
            release.checksums(path)
            line = (path / "SHA256SUMS").read_text()
            self.assertTrue(line.endswith("  volvo.tar.gz\n"))
            self.assertNotIn("unrelated", line)


if __name__ == "__main__":
    unittest.main()
