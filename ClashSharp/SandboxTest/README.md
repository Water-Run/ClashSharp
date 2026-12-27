# ClashSharp SandboxTest

Offline Windows 11 package smoke tests with explicit candidate selection and
owned Sandbox sessions. The host requires PowerShell 7.4 or later and the
installed `wsb.exe` CLI. Guest scripts and contract tests support Windows
PowerShell 5.1. The runner does not enable Windows features or change host
packages, certificates, services, or proxy settings.

## Usage

Prepare a verified candidate without launching a guest:

```powershell
.\Run-SandboxTest.ps1 -PayloadPath D:\candidate\payload
```

Run the implemented offline scenarios for a development candidate:

```powershell
.\Run-SandboxTest.ps1 -PayloadPath D:\candidate\payload `
    -Scenario 'install-only,launch-no-proxy' -AllowSelfSignedCandidate -Launch
```

`-AllowSelfSignedCandidate` permits an explicitly selected self-signed
development certificate that the host does not trust. It does not add host
trust. The exact public certificate is temporarily added to **the guest's
LocalMachine/TrustedPeople** store, and AppX verifies the package during
deployment. A Windows 11 guest rejected current-user-only trust with
`0x800B0109` during actual validation.

The required source is the exact payload directory containing
`payload-provenance.json`. The runner copies only its four supported payload
files; it never searches the general artifacts tree or picks files by date.
Host checks bind lengths, SHA-256, MSIX identities, executable bytes, and signer
identity to the selected provenance. Guest checks revalidate the copied bytes.

## Executed scenarios

- `install-only` installs the selected dependency and application, verifies the
  exact package registration, then removes resources introduced by the test.
- `launch-no-proxy` additionally starts the installed executable, reads its
  actual Windows package identity, requires a live main window throughout
  a 30-second observation interval, and verifies current-generation SQLite
  startup evidence (it works without a preinstalled Mihomo service since `1f3fd4b9`).
- `cleanup-uninstall` stages the complete 10-file release directory (`Setup.exe`
  plus adjacent `payload/`, `licenses/`, and `metadata/`), runs
  `Setup.exe --verify-payload`, drives `Setup.exe` through UI Automation to
  install the app, Mihomo service, and certificate, verifies live launch and
  startup evidence, then drives `Setup.exe` through complete uninstall and
  verifies zero leftover package, package data, `Program Files`, `ProgramData`,
  certificates, service, processes, desktop shortcut, or proxy changes.
- `startup-with-proxy-config` performs the full `Setup.exe` installation and
  initial launch, writes a bounded offline `config.yaml` into the verified
  current data generation, and relaunches the packaged app for a second 30-second
  stability and startup-evidence pass. This simulates an external change to the
  generated file. Both the restored runtime and the preserved replacement must
  match their original hashes before complete `Setup.exe` uninstall and cleanup.

All implemented scenarios require an initially disabled guest proxy, disabled
networking, read-only inputs, and no preexisting target package, certificate,
service, or staging directory.

`real-proxy-optional` and `all` remain rejected before any guest starts.
`Test-SandboxReportContract.ps1` exercises all four implemented scenarios and
negative fixtures under both Windows PowerShell 5.1 and PowerShell 7 in CI.

Startup evidence now resolves the log through `Data/v1/current-generation.json`, verifies its
payload hash and matching immutable generation marker, and rechecks the pointer after the
read-only query. It rejects stale legacy logs, invalid descriptors and redirected paths.
On launch failure, `startup-diagnostic.json` records only structural presence, stable step/code
tokens and exception type names. Raw log lines, exception messages and credentials are omitted.

## Isolation and reports

- Each run gets a new run ID and explicitly reserved Sandbox ID. An exclusive
  runner mutex prevents concurrent ClashSharp runners from overlapping.
- Only the generated input directory is mapped read-only. A separate fresh
  directory accepts guest reports. Networking, clipboard, audio, video,
  printer, and virtual GPU sharing are disabled.
- The guest entry point refuses a host path or account before importing helpers.
  It then validates its Windows client build, architecture, account, profile,
  machine identity, original plan digest, and actual read-only mapping.
  Registry evidence is used because CIM queries fail in some Sandbox images.
- The host accepts only complete schema 2 reports bound to the original plan,
  candidate, run and Sandbox IDs. Required steps, their order and durations,
  typed fields, package identity, and all cleanup checks must agree.
- Guest errors include stable step/type/HRESULT codes; raw exception messages,
  proxy values, private configurations and machine environment dumps are not
  written to reports.
- The host checks the current session list and stops its reserved ID if present.
  Once the ID is absent, it compares input hashes and verifies the host's
  proxy fingerprint. It does
  not terminate other Sandbox sessions or proxy processes.
- CLI calls have deadlines and drained cancellation. The desktop connection
  command does not redirect pipes that its surviving child can inherit.

Evidence remains under `.sandbox/runs/<runId>/`. `reports/result.json` is the
guest's terminal report; `host-result.json` separately records guest acceptance,
Sandbox disposal, unchanged inputs and unchanged host proxy. An unaccepted
guest report or failed host postcondition causes a failing command.

Run the host-only contract suite with either supported PowerShell edition:

```powershell
.\Test-SandboxReportContract.ps1
```

These tests exercise real fixture bytes and rejected evidence without any
package, certificate, service, or proxy mutation. They cannot establish
production installer readiness or prove an arbitrary guest is trustworthy.

## Installed network acceptance

Run this additional test **inside a disposable Windows Sandbox** with networking
enabled. It changes the guest's Windows proxy, starts a TUN adapter and deliberately
stops the test generation's service child once to check automatic recovery.
The four offline scenarios above keep their original network restrictions.

Use a local copy of the same source and build inputs that produced the installed
package. Install the package with its transparent proxy service, start Clash# once
to initialize its data directory, and leave takeover disabled. The guest needs
the pinned SDK, a locked restore and staged GeoData. From the repository root run

```powershell
./ClashSharp/SandboxTest/Test-InstalledNetwork.ps1
```

The runner requires the Sandbox account, an idle installed service and the expected
package identity. Only this build opts into the additional test. The test creates
a separate data generation, two loopback HTTP endpoints and a simulated subscription.
It checks the Windows proxy, a held CONNECT tunnel, rejected updates, pinning, TUN
traffic and child recovery. The request target is the documentation address
`192.0.2.60`. The endpoints respond locally and never forward a request.

Export the TRX and `evidence.json` from the results directory, then discard the
guest and verify the host proxy is unchanged. The test uses the application's
production services and the installed Windows service. It does not drive the
packaged WinUI window or replace the active package data pointer. It copies the
installed product binaries into a disposable test host and checks each digest.
The `product.json` receipt records these digests and the WinHTTP restoration result.

## Optional Store experiments

Clash# 1.0.0 ships only through the standalone installer. The following
developer tests exercise a separate local package family. They are outside
the release checklist. Keep their outputs out of the standalone installer ZIP.

Use a fresh Windows Sandbox. Keep the host checkout and preview delivery read-only.
Use the pinned Windows SDK x64 SignTool in the guest. The preview test creates a
nonexportable certificate inside the guest and never sends its key to the host.
The account, platform, package family, digests, signer and clean starting state
are checked before activation.

1. On the host, run `./ClashSharp/Installer/build-store.ps1 -Mode Preview` after
   preparing the locked build and source inputs. Calculate SHA-256 for
   `delivery/store-package.json` and the matching internal `Setup.exe`.
2. Copy the complete internal release to the guest. Map the preview delivery
   and test scripts read-only. Supply the host hashes independently of the guest.
   From Windows PowerShell 5.1 inside the guest, run the following command with
   the actual input locations and host-observed digests.

```powershell
./ClashSharp/SandboxTest/Test-StorePreview.ps1 -PreviewDirectory $previewDelivery -ReceiptSha256 $receiptHash -ResultsDirectory $newResults -SetupPath $internalSetup -SetupSha256 $setupHash
```

3. Omitting both Setup arguments checks preview installation, launch and cleanup.
   Providing both also installs and removes the standalone edition in this guest.
   The test checks the exact WPF diagnostics and buttons for each channel state,
   first declines removal and checks the unchanged service and data pointer,
   then confirms standalone removal and verifies a second Store startup.
   The preview MSIX and its verified x64 runtime dependency are supplied to
   Windows in one deployment. Preserve every failed report if Windows is still
   retiring a shared dependency from a prior run.
4. For a separate real-traffic run use a fresh guest, a writable guest-local
   checkout with a locked restore and staged GeoData, and add `-ExerciseNetwork`.
   The test checks real WinINet traffic and WinHTTP restoration while the standalone
   service remains installed. Its `networkRawFingerprintChanged` field reports
   changes to the opaque Windows connection records separately. The ordinary
   offline run and maintenance steps still compare the full proxy fingerprint.
5. Inspect `store-validation.json`, including any framework cleanup errors and
   the final registered package set. Verify that the guest is closed, the host
   proxy fingerprint is unchanged and no input hashes changed. A local Developer
   signature cannot qualify Store signing, updates or public availability.

See the [distribution and qualification record](../../docs/reviews/2026-12-27-store-distribution.md).
