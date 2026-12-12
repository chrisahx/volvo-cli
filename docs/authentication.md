# Authentication

Authentication is implemented; **real Volvo consent/callback acceptance and token
rotation still require owner-run validation**. Scope-limited vehicle/telemetry
reads are documented in [commands.md](commands.md). Never send credentials, authorization URLs, callbacks or tokens
through chat, issue reports or screenshots.

Use `volvo auth --help` to discover all four operations; each subcommand has
its own options and examples (`volvo auth login --help`, for example). Help and
`--json --help` never prompt, contact Volvo, open a browser, start a listener or
create authentication/key/certificate state. The global `--json` option applies
to all operations; only login accepts `--manual` or `--no-browser`.

## Quick start

From the repository, prefix each `volvo` command below with
`dotnet run --project src/Volvo.Cli --`, or use your published standalone executable.
Use an interactive terminal with stdin, stdout and stderr attached to it.

Desktop setup (with the .NET 10 SDK installed):

```sh
dotnet dev-certs https --trust
volvo auth login
volvo auth status --json
volvo auth refresh --json
```

Login prompts without echo for your published app's client ID, client secret and
VCC API key. It starts HTTPS on **localhost:8443 before opening the browser**.
Finish Volvo consent in the browser. The callback page contains no code, tokens,
external resources or provider messages. A port/certificate failure is an error,
never an HTTP fallback. Ctrl+C or Escape cancels; the whole login has a five-minute
deadline, including prompts. Individual OAuth operations have a 30-second deadline.

The CLI looks for a valid current-user .NET development HTTPS certificate. It must
have a localhost SAN, server-auth usage, private key and locally trusted chain.
On Windows/macOS approve the trust prompt. On Linux, .NET 10 supports
`dotnet dev-certs https --trust`, but browser trust (particularly Firefox/NSS or
a separately packaged browser) may need additional setup. Follow Microsoft's
[development certificate guidance](https://learn.microsoft.com/aspnet/core/security/enforcing-ssl#trust-the-aspnet-core-https-development-certificate).
Both the OS and the browser must trust the certificate; do not click through
certificate warnings. We do not install certificates, elevate privileges, or
disable TLS verification automatically. Volvo HTTPS always uses normal validation.

A standalone executable needs no .NET installation to run. Certificate setup is a
separate prerequisite: provision a trusted localhost PFX as described below, or
use manual login, which requires no local certificate.

## Headless Debian: manual completion

```sh
volvo auth login --manual
```

If connecting via SSH, use a terminal session (`ssh -t user@debian`).
The CLI prints a sensitive authorization URL. Open it on a trusted browser machine,
authenticate and grant consent. After redirect, the browser may display an
unreachable `https://localhost:8443/callback?...` page. Copy the **complete address**
and paste it into the CLI's hidden callback prompt. Do not copy just the code.
Ensure no unrelated service is listening on localhost:8443 on the browser machine.

Manual mode starts no listener, launches no browser, and needs no certificate on
Debian. It still validates the exact registered destination, state, duplicate
parameters and denial before exchanging the code once. The pasted callback is not
printed back or persisted. URL acceptance is enforced by Volvo; if Volvo prevents
manual completion, use the tunneled HTTPS listener instead, not a password/device
flow or an unregistered redirect.

## HTTPS callback via SSH tunnel

Use this when the browser is on a different machine but the CLI should receive a
real callback. Provision a localhost server certificate trusted on **both Debian
and the browser machine**. Keep the PFX/private key private on Debian; only distribute
the appropriate public trust certificate through your own trusted setup process.

On the browser machine, forward loopback only (with IPv6 where available):

```sh
ssh -N -o ExitOnForwardFailure=yes \
  -L 127.0.0.1:8443:localhost:8443 \
  -L '[::1]:8443:localhost:8443' user@debian
```

If IPv6 is unavailable, omit its forwarding rule and ensure no unrelated IPv6
localhost listener can receive the callback. In a separate interactive SSH session
on Debian, run:

```sh
volvo auth login --no-browser
```

This starts the protected HTTPS callback listener and prints the URL instead of
launching a browser. Open it on the machine with the tunnel. Keep the tunnel open
until login finishes. `--manual` and `--no-browser` cannot be combined. Never bind
the tunnel or callback to a public interface.

## Explicit certificate

Set `VOLVO_CALLBACK_CERTIFICATE` to an **absolute PFX path**. The private key must
be protected, the PFX's parent directory private, and neither path may be linked.
The certificate must already be trusted by the local OS and the browser. For an
intermediate CA, install the required public intermediate chain as well.

On Linux/macOS require current-user ownership, directory mode 0700 and file mode
0600, with no hard links. For example, after provisioning your PFX:

```sh
chmod 700 "$HOME/.config/volvo-cli/certs"
chmod 600 "$HOME/.config/volvo-cli/certs/localhost.pfx"
export VOLVO_CALLBACK_CERTIFICATE="$HOME/.config/volvo-cli/certs/localhost.pfx"
```

On Windows use a current-user directory and protected current-user-only ACLs on
both the directory and PFX. For files/directories you own, PowerShell can construct
those ACLs explicitly (replace the path):

```powershell
$env:VOLVO_CALLBACK_CERTIFICATE = "$env:LOCALAPPDATA\volvo-cli\certs\localhost.pfx"
$sid = [System.Security.Principal.WindowsIdentity]::GetCurrent().User
$directory = Split-Path -Parent $env:VOLVO_CALLBACK_CERTIFICATE
$directoryAcl = [System.Security.AccessControl.DirectorySecurity]::new()
$directoryAcl.SetOwner($sid)
$directoryAcl.SetAccessRuleProtection($true, $false)
$directoryAcl.AddAccessRule([System.Security.AccessControl.FileSystemAccessRule]::new(
    $sid, 'FullControl', 'ContainerInherit,ObjectInherit', 'None', 'Allow'))
Set-Acl -LiteralPath $directory -AclObject $directoryAcl
$fileAcl = [System.Security.AccessControl.FileSecurity]::new()
$fileAcl.SetOwner($sid)
$fileAcl.SetAccessRuleProtection($true, $false)
$fileAcl.AddAccessRule([System.Security.AccessControl.FileSystemAccessRule]::new(
    $sid, 'FullControl', 'Allow'))
Set-Acl -LiteralPath $env:VOLVO_CALLBACK_CERTIFICATE -AclObject $fileAcl
```

The PFX password is requested without echo unless supplied through
`VOLVO_CALLBACK_CERTIFICATE_PASSWORD`. An empty password is accepted for an
otherwise protected PFX. Do not pass passwords as ordinary command-line arguments.
A configured invalid PFX never silently falls back to another certificate.
Manual mode ignores certificate configuration because it runs no listener.

## Configuration and scopes

Optional environment inputs (inject through your local secret manager rather than
typing secrets into shell history):

| Variable | Purpose |
| --- | --- |
| `VOLVO_CLIENT_ID` | Published app's OAuth client ID; hidden prompt if absent |
| `VOLVO_CLIENT_SECRET` | OAuth client secret; hidden prompt if absent |
| `VOLVO_API_KEY` | VCC resource API key; hidden prompt if absent; never sent to OAuth |
| `VOLVO_SCOPES` | Obsolete; ignored by CLI login |
| `VOLVO_CALLBACK_CERTIFICATE` | Optional absolute private localhost PFX path |
| `VOLVO_CALLBACK_CERTIFICATE_PASSWORD` | Optional PFX password; otherwise hidden prompt |

Environment credentials apply to login, not to an existing saved refresh.
Refresh uses the encrypted credentials originally saved with that login.
Changing registration/credentials or requesting additional scopes requires login
again. No secrets are accepted as command options.

Browser, manual and no-browser CLI login always request the same complete
[owner-approved scope list](commands.md#scopes), including location and GET-only
command discovery/accessibility. `VOLVO_SCOPES` is obsolete: absent, empty, narrower
or unlisted legacy values cannot alter the request. No `offline_access`,
action-specific or unlisted scopes are added, and no action command is exposed.

Existing sessions require one new `volvo auth login` to request expanded
permissions. Exporting variables or refreshing cannot add consent; refresh does
not request expanded scopes. Your registration must permit the complete request,
and broader consent does not guarantee support for every vehicle feature.
Only returned granted scopes are persisted and reported; omitted scope metadata
remains unknown, never the requested list. Location remains opt-in for aggregated
reports despite being included in login consent. SDK hosts choose their own scopes.

## Persistence, unattended use and recovery

```sh
volvo auth status --json
volvo auth refresh --json
volvo auth logout --json
```

- Status is local-only; it does not refresh or prove that Volvo still accepts a token.
  It reports provider, expiry and returned granted scopes, never credentials.
  Access-token expiry and provider-reported refresh-token expiry are distinct;
  unknown refresh expiry does not mean unlimited lifetime. Renewal does not promise
  a fixed lifetime or an extension of the grant.
- Refresh explicitly makes **one** refresh attempt even when access is not expired,
  atomically saves rotated tokens, and returns metadata only. It never prompts or
  launches a browser. Missing authorization returns exit 3 with login guidance.
- JSON login and login with redirected input/output return
  `authorization_required` without reading credentials, sending HTTP, or opening a
  browser. Initial consent cannot be automated through JSON/stdin.
- Refresh intent is persisted before sending. Ambiguous failure, cancellation,
  invalid grant or a crash cannot trigger blind replay. A subsequent refresh fails
  with login guidance; do not delete refresh-pending state manually.
- The provider's new refresh token replaces the old token; an omitted replacement
  retains the old one. Returned scopes are respected. Expiry is derived from the
  response, not a hardcoded session lifetime.
- Volvo's current documentation says rotation is enabled by default, “Remember me”
  can extend the grant, and eventual reauthentication is required (documented maximum
  grant duration is three months under continuous refresh). This is not a promise
  that a given grant lasts three months.
- Logout removes local secrets/selection and retries only associated managed-key
  cleanup. It does not revoke tokens remotely, securely erase SQLite, or delete an
  external encryption key or your callback certificate.
- The existing [storage protections](../README.md#local-security) remain unchanged.
  File-key fallback is reported with `file_key_storage` on first save, including
  a human warning. Existing saved keys never silently switch provider.

## Owner-run acceptance checklist

Do these locally, never in CI or through chat:

1. Desktop: trust the localhost certificate, login, and inspect `auth status --json`.
2. Run `auth refresh --json`, restart the CLI, and repeat to check rotation and save.
3. On Debian without Secret Service: manually login and confirm the private-file
   warning; restart and refresh successfully without a browser or SDK installed.
4. Verify manual callback acceptance, or use the real tunneled callback path.
5. Check denial, Ctrl+C, timeout, bad certificate/occupied port, then logout.
6. Share only success/failure categories if reporting results—no URLs, tokens,
   credentials or identifying provider responses.

The offline suite covers protocol requests, real generated-certificate loopback
HTTPS, callback validation/duplication, port failure, ignored external Kestrel
configuration, certificate checks, lifecycle/concurrency, command output and
secret-free errors. It cannot establish real Volvo compatibility or cross-OS
certificate/browser integration by itself.
