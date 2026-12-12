# Building, installing and releasing

No public release, tag or NuGet publication was created by this implementation.
Owner approval and the live checks in `PLAN.md` remain required.

## Local archives and installation

```sh
dotnet publish src/Volvo.Cli -c Release -r linux-x64 -p:PublishProfile=Standalone -p:Version=0.1.0-smoke -o artifacts/publish
python3 scripts/release.py package-cli --tag v0.1.0-smoke --rid linux-x64 --publish artifacts/publish --output artifacts/release
python3 scripts/release.py checksums artifacts/release
```

Archives contain only the executable, LICENSE and THIRD-PARTY-NOTICES.txt.
The script rejects unexpected publish sidecars rather than silently dropping a
runtime dependency. Notices include restored dependency license metadata and
supplied license/NOTICE texts, including both .NET and ASP.NET runtime notices
(the CLI HTTPS callback uses ASP.NET; Core does not).

Linux/macOS installer, **after an approved GitHub Release exists**:

```sh
bash install.sh
bash install.sh --version vX.Y.Z --install-dir "$HOME/.local/bin"
```

Defaults: latest stable CLI and `~/.local/bin/volvo`. Supports x64/ARM64 Linux
and macOS. Requirements: Bash, curl, tar, ordinary Unix tools, sha256sum or shasum.
`VOLVO_INSTALL_DIR` overrides the default directory. `VOLVO_REPOSITORY_URL`
explicitly overrides the HTTPS release repository; trust its operator before use.
No sudo, profile edits, auth prompts or auth-store changes. Add the directory to
PATH yourself. Downloads are checksum-verified; unexpected, duplicate, linked,
non-regular and traversal archive members are rejected **before** extraction.

The installer privately stages a versioned bundle, checks version/help, then
atomically switches the `volvo` symlink. Failure preserves the existing command;
previous `.volvo-bundles` remain for running processes/rollback and may be removed
manually when no longer used. Checksums give integrity, **not publisher identity**.
Do not execute an untrusted installer or binary just because it has a checksum.

Windows: download the matching win-x64/win-arm64 ZIP and SHA256SUMS; compare
`Get-FileHash -Algorithm SHA256`, extract into a private user directory, and add
that directory to PATH. Preserve LICENSE/notices alongside `volvo.exe`.
No Windows installer or automatic PATH changes are provided.

All binaries are initially **unsigned/not notarized**. Ordinary OS dependencies
are required, but no .NET runtime/SDK: Linux targets glibc (not Alpine/musl), ICU,
OpenSSL, libstdc++ and ca-certificates. Debian bookworm prerequisites:

```sh
apt-get install ca-certificates libicu72 libssl3 libstdc++6
```

Native SQLite extracts to .NET's per-user bundle extraction location. Use an
absolute, private, non-shared `DOTNET_BUNDLE_EXTRACT_BASE_DIR` when overriding it;
protect extraction paths against other users. Do not use shared writable caches.
Manual login needs no local callback certificate; browser/tunneled HTTPS login
still needs the protected/trusted certificate described in authentication.md.

## Workflows and gates

- `ci.yml`: offline three-OS tests, formatting, package consumer, installer/script
  checks and the reusable six-platform standalone build.
- `build-standalone.yml`: native publishes/extracted-executable smoke tests on
  linux-x64, linux-arm64, osx-x64, osx-arm64, win-x64 and win-arm64 matching runners;
  real-archive Unix installer tests; Linux x64 Debian no-.NET/SQLite/terminal check.
  Hosted ARM/intel runner availability depends on the repository's GitHub plan.
- `release-cli.yml`: only `vMAJOR.MINOR.PATCH[-prerelease]` tags; offline validation,
  six builds, six archives/checksums, protected GitHub Release. Only stable CLI
  releases update latest; prereleases use latest=false.
- `release-core.yml`: independent `core-v...` tags; offline tests, isolated package
  restore/compile/run, `.nupkg`/checksums attached to a protected SDK GitHub Release.
  All SDK releases use latest=false, so they cannot replace installer latest.

Configure the `github-release` environment with required reviewers **before**
using release tags. Publishing permissions exist only on publishing jobs. Do not
push tags without owner approval. Tag versions are validated and supplied to the
build without editing the other component's source version. No NuGet.org upload
step exists: package-ID ownership, approval and trusted publishing are separate.

Repository LICENSE is MIT. Current restored top-level dependency license metadata
is MIT/Apache-2.0; runtime redistributions also carry bundled third-party notices.
Generated notice inclusion was exercised on Linux x64. The release approver must
review the actual notices for each platform/version, especially after dependency
updates; a metadata index is not a legal compliance guarantee. Packaging and
installer code are adapted from the MIT-licensed sibling Monta CLI by chrisahx.

Owner acceptance before release: consent/callback trust, refresh and rotation,
read-only GETs from each API family, actual vehicle capabilities/permissions,
restart/headless Debian without Secret Service, six CI artifacts and notices,
platform-native vault/terminal behavior, and application terms/public-use approval.
Offline tests cannot establish any of these live or legal gates.
