# Changelog

All notable changes to Clash# are recorded in this file. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

Each released version has a heading of the form `## [x.y.z] - YYYY-MM-DD`. The release tooling takes the section whose version equals `VersionPrefix` in [`Directory.Build.props`](./Directory.Build.props) as the release notes. A version still in development is headed `## [x.y.z] - Unreleased`, and a release cannot be packaged from it.

## [1.0.0] - Unreleased

Clash# is a native [Mihomo](https://github.com/MetaCubeX/mihomo) proxy client for Windows built with C#, .NET 10 and WinUI 3.

### Added

- **Master Control**: a wall of 74 live tiles for core status, rates, traffic, the current node and its latency, connections, subscription usage and expiry, DNS, core memory and uptime, and the public exit IP. Tiles can run actions, toggle settings, be reordered by dragging and be pinned or unpinned. The tile editor offers searchable selection, built-in layout templates and saved custom templates.
- **Modes** named by their effect on the network: Disabled, Standby (direct), Rule-based takeover and Take over everything (global). Transparent proxy (TUN) runs through the Mihomo Windows service. When the service is not deployed, takeover uses the Windows system proxy.
- **Recovery**: exiting restores the system proxy that Clash# owns, a recovery process restores it after a crash, leftovers are cleared at the next launch or at sign-in, and the service restarts the core within limits when it stops unexpectedly.
- **Startup checks and Windows integration**: checks for an external mihomo process, occupied ports, an enabled manual proxy and other TUN or VPN adapters, with safe fixes. Separate diagnoses and reversible fixes for WSL, terminals and Microsoft Store apps.
- **Windows notifications** with a master switch and three levels, subscription expiry and quota reminders, and failure notices that carry the same reason and support code as the page.
- **Notification-area icon** with a native menu whose items and order are configurable, and an optional colored status indicator.
- **Profiles, subscriptions and nodes**: import from a subscription URL or a file, profile version history, automatic subscription updates, proxy-group selection, latency tests, rules, active connections and logs.
- **Triggers** that run an ordered list of actions once all of their conditions are met, with the time each trigger last ran.
- **Local MCP server** for agents. It is off by default, listens only on the loopback address, requires a token and grants each permission through its own switch.
- **Setup.exe** installs, repairs, updates and removes Clash# and its optional Mihomo service. Setup configures package trust automatically. Uninstall removes unneeded certificates added by Setup by default. You can keep them instead. The transaction journal preserves this choice across interruptions.
- **Data portability**: export and import of settings, optionally with proxy configurations and subscriptions; log export as an SQLite database; long-term statistics for traffic, connections, node health and rule hits, with a cleanup preview. Raw connection records are kept for 90 days.
- **Mainland China display options** for region names, flags and a small set of masked terms. They change only what the interface displays.
- **Eight interface languages**, switched instantly: English, Simplified Chinese, Traditional Chinese, French, German, Russian, Korean and Persian, with right-to-left layout for Persian. Numbers, units and dates follow the Windows regional format.
- **Update check**: the About page checks GitHub Releases for a newer version. Updates are installed with the new `Setup.exe`.

### Fixed

- Terminal and WSL repairs retain local proxy exclusions and restore the original Windows environment variable types. Changes made later by other applications are preserved.
- Startup detects a missing runtime manifest when generated files remain. Import rejects ambiguous XML sections before confirmation.
- The update checker discards conflicting cache validators. Large text users can scroll the first-link prompt and select tiles in the editor.

### Security

- The Mihomo service accepts commands only from processes of the installed Clash# package and runs the core with its own GeoData and a fixed set of safe options. Profiles cannot supply download addresses, extra listeners or credentials to the service.
- MCP tokens and controller credentials are protected with Windows data protection. The copied MCP client configuration is excluded from clipboard history and cloud sync.
- The bundled mihomo core is scanned with `govulncheck` before release, NuGet dependencies are audited on every build, and the package ships a CycloneDX software bill of materials with the third-party notices.

### Known limitations

- The release is signed with a long-lived self-signed certificate, so the administrator prompt shows an unknown publisher. Verify the download as described in [SECURITY.md](./SECURITY.md#verifying-a-download).
- Clash# is designed for one interactive user per computer and does not isolate traffic between several signed-in users.
- Internal test packages and CI packages use a different signing identity and cannot be upgraded in place. Back up your data, uninstall them with their own `Setup.exe`, then install the release.
- In Persian, the window title bar stays left-to-right so that its content matches the system caption buttons.
