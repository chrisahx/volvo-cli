#!/usr/bin/env python3
"""Offline-after-restore check: consume the packed SDK without a project reference."""
import argparse
import json
import shutil
import os
from pathlib import Path
import subprocess
import tempfile
import zipfile

ROOT = Path(__file__).resolve().parents[1]


def run(*args, env=None):
    subprocess.run(args, cwd=ROOT, env=env, check=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--version", default="0.1.0")
    parser.add_argument("--output", type=Path)
    args = parser.parse_args()
    with tempfile.TemporaryDirectory(prefix="volvo-core-consumer-") as directory:
        work = Path(directory)
        feed = work / "feed"
        run("dotnet", "pack", str(ROOT / "src/Volvo.Core"), "-c", "Release", "-p:Version=" + args.version, "-o", str(feed))
        package = next(feed.glob("Volvo.Core.*.nupkg"))
        with zipfile.ZipFile(package) as archive:
            assert not any("Volvo.Cli" in name for name in archive.namelist())
            assert "README.md" in archive.namelist()
        consumer = work / "consumer"
        consumer.mkdir()
        (consumer / "Consumer.csproj").write_text("""
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework></PropertyGroup>
  <ItemGroup><PackageReference Include="Volvo.Core" Version="0.1.0" /></ItemGroup>
</Project>
""".replace("0.1.0", args.version), encoding="utf-8")
        (consumer / "Program.cs").write_text("""
using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Volvo.Core;
using Volvo.Core.Models;
using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
var auth = new VolvoAuthClient(http);
var credentials = new VolvoClientCredentials {
    ClientId = "offline-placeholder", ClientSecret = "offline-placeholder",
    Authentication = ClientAuthentication.Basic
};
var client = new VolvoClient(http, new FixedTokens(), "offline-api-key");
var state = new EnergyState();
if (!VolvoClient.IsValidVin("YV1TEST1234567890")) throw new Exception("VIN validation");
Console.WriteLine(VolvoAuthClient.ExpectedIssuer);
sealed class FixedTokens : IVolvoTokenProvider {
    public ValueTask<string> GetAccessTokenAsync(CancellationToken ct = default) => ValueTask.FromResult("offline-token");
    public ValueTask<string> RenewAccessTokenAsync(string rejected, CancellationToken ct = default) => throw new NotSupportedException();
}
""", encoding="utf-8")
        env = dict(os.environ, NUGET_PACKAGES=str(work / "packages"))
        run("dotnet", "restore", str(consumer), "--source", str(feed), env=env)
        assets = json.loads((consumer / "obj/project.assets.json").read_text(encoding="utf-8"))
        assert set(assets["libraries"]) == {"Volvo.Core/" + args.version}, assets["libraries"]
        run("dotnet", "run", "--project", str(consumer), "--no-restore", env=env)
        if args.output:
            args.output.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(package, args.output / package.name)


if __name__ == "__main__":
    main()
