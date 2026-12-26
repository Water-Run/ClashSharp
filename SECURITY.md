# Security Policy

Clash# changes system-wide network settings, runs a Windows service as LocalSystem and installs a package certificate. Please report suspected vulnerabilities privately so that users can receive a fix before details become public.

## Supported versions

| Version | Supported |
| :--- | :--- |
| Latest release on the [Releases](https://github.com/Water-Run/ClashSharp/releases) page | Yes |
| Earlier releases | No. Upgrade with the latest `Setup.exe` |
| CI packages, internal candidates and local development builds | No |

## Reporting a vulnerability

Report privately through [GitHub private vulnerability reporting](https://github.com/Water-Run/ClashSharp/security/advisories/new). Do not open a public issue, discussion or pull request for a suspected vulnerability.

Please include:

- the Clash# version shown on the **About** page, and the Windows edition and build;
- the affected component: app, Mihomo service, recovery process, installer, MCP server or release packaging;
- the steps to reproduce, the expected and the observed behavior, and the impact you think an attacker gains;
- whether the problem needs administrator rights, a second local user, a malicious subscription or a network position.

Do not attach real subscription URLs, MCP tokens, controller secrets or personal data. Synthetic configurations are enough.

The maintainer aims to acknowledge a report within 7 days. Confirmed issues are fixed on `main` first and then released; the advisory is published with the release that contains the fix and credits the reporter unless you ask otherwise.

## Security boundaries

These boundaries are part of the design. A way to cross one of them is a vulnerability.

| Component | Boundary |
| :--- | :--- |
| Mihomo service (LocalSystem) | The local pipe admits the installed package for its owner, elevated administrators and LocalSystem. Requests also require the deployment token. The service checks configuration and proxy list entries before launch. The app downloads HTTP proxy lists as the interactive user. HTTP rule providers still use the core’s own cache. |
| MCP server | Off by default. Listens only on the loopback address, requires a bearer token and rejects requests whose `Host` or `Origin` is not the loopback endpoint. Every permission is a separate switch, and tools cannot grant themselves permissions. |
| Installer | Runs as the current user and elevates only the machine-wide steps. The elevated helper verifies the payload digests, the package identity and its own Authenticode signature before it changes the machine. |
| Untrusted input | Subscriptions, profiles, imported data packages and remote responses are size-limited data. They must not cause code execution, file access outside the app's data, or changes to the app's controller binding or secret. |
| Secrets | MCP tokens are encrypted with Windows data protection. The controller credential is stored unencrypted in the app's local settings under your Windows account, so code running as that account can read it. Neither may appear in logs, notifications, exported diagnostics or clipboard history. |

The following are outside the threat model:

- isolation between several users signed in to the same computer. Transparent proxy controls the routing and DNS of the whole computer, and Clash# is designed for one interactive user;
- code that already runs inside the Clash# process, as an administrator or as LocalSystem;
- code that already runs as your Windows account when you approve an administrator prompt for `Setup.exe`. Windows does not treat User Account Control as a security boundary, and such code can tamper with files your account owns;
- vulnerabilities in the upstream [mihomo](https://github.com/MetaCubeX/mihomo) core. Report them upstream. If the core bundled with Clash# is affected, tell us as well so that we can update it;
- a modified `Setup.exe` from an untrusted source. Verify downloads as described below.

## Verifying a download

Clash# uses a long-lived self-signed release certificate. On a new computer Windows may show an unknown publisher or a [SmartScreen reputation warning](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/smartscreen-reputation). A warning alone does not establish the origin of a file. Setup checks its own signature, but someone who replaces the entire installer can replace the expected certificate too. Verify the archive before running it.

1. Download the ZIP and `SHA256SUMS.txt` from the same release on the [Releases](https://github.com/Water-Run/ClashSharp/releases) page.
2. Compare the archive hash with the value in `SHA256SUMS.txt`:

   ```powershell
   Get-FileHash -Algorithm SHA256 .\ClashSharp-1.0.0-win-x64.zip
   ```

3. After extracting the archive, check that `Setup.exe` carries the release signature:

   ```powershell
   (Get-AuthenticodeSignature .\Setup.exe).SignerCertificate |
       Format-List Subject, Thumbprint, NotAfter
   ```

   The subject must be `CN=WaterRun, OU="Clash#"` and the thumbprint `59ED7BC900A39027FBEBCEE33D6AF3AC2A954773`. The certificate is valid until 2036-11-14. Check these values against this repository independently of the downloaded archive. Stop if the archive digest differs, the signature is missing or damaged, or the signer does not match. Respect devices' application control policies.

## Package certificate

The full installer contains the package certificate. After verification and administrator approval it configures Windows Trusted People for the package. No manual import into Trusted Root Certification Authorities is required. See Microsoft's [MSIX certificate guidance](https://learn.microsoft.com/en-us/windows/msix/msix-troubleshooting-guide). If a required file is missing or damaged, obtain the full archive again. If installation was interrupted, reopen the matching Setup and follow its recovery prompt.

Use `Setup.exe` to uninstall. The default removes unneeded package certificates that Setup recorded as its own. It preserves pre-existing trust and retains machine trust while a package still references it. Turning off the certificate removal switch leaves the trust in place and releases the installer's ownership. A later installation treats that trust as pre-existing. Removing the app alone in Windows Settings may leave the service and certificates behind.
