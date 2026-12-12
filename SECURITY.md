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
| Mihomo service (LocalSystem) | Accepts commands only over a named pipe restricted to the interactive owner, and only from processes of the installed Clash# package family. Staged configurations are validated before the service uses them. |
| MCP server | Off by default. Listens only on the loopback address, requires a bearer token and rejects requests whose `Host` or `Origin` is not the loopback endpoint. Every permission is a separate switch, and tools cannot grant themselves permissions. |
| Installer | Runs as the current user and elevates only the machine-wide steps. The elevated helper verifies the payload digests, the package identity and its own Authenticode signature before it changes the machine. |
| Untrusted input | Subscriptions, profiles, imported data packages and remote responses are size-limited data. They must not cause code execution, file access outside the app's data, or changes to the app's controller binding or secret. |
| Secrets | MCP tokens and controller credentials are protected with Windows data protection and must not appear in logs, notifications, exported diagnostics or clipboard history. |

The following are outside the threat model:

- isolation between several users signed in to the same computer. Transparent proxy controls the routing and DNS of the whole computer, and Clash# is designed for one interactive user;
- code that already runs inside the Clash# process, as an administrator or as LocalSystem;
- code that already runs as your Windows account when you approve an administrator prompt for `Setup.exe`. Windows does not treat User Account Control as a security boundary, and such code can tamper with files your account owns;
- vulnerabilities in the upstream [mihomo](https://github.com/MetaCubeX/mihomo) core. Report them upstream. If the core bundled with Clash# is affected, tell us as well so that we can update it;
- a modified `Setup.exe` from an untrusted source. Verify downloads as described below.

## Verifying a download

Official releases are signed with a long-lived self-signed release certificate. Windows therefore shows the publisher as unknown in the administrator prompt. Setup accepts only an unmodified signature from this exact certificate, but someone who can replace the whole `Setup.exe` can also replace the certificate it expects. Verify the download before you run it:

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

   The subject must be `CN=WaterRun, OU="Clash#"` and the thumbprint `59ED7BC900A39027FBEBCEE33D6AF3AC2A954773`. The certificate is valid until 2036-11-14. A release signed by any other certificate is not an official Clash# release.
