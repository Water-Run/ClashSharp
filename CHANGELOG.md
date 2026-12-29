# Changelog

All notable changes to Clash# are recorded in this file. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

Each released version has a heading of the form `## [x.y.z] - YYYY-MM-DD`. The release tooling takes the section whose version equals `VersionPrefix` in [`Directory.Build.props`](./Directory.Build.props) as the release notes. A version still in development is headed `## [x.y.z] - Unreleased`, and a release cannot be packaged from it.

## [1.0.0] - Unreleased

Clash# is a native [Mihomo](https://github.com/MetaCubeX/mihomo) proxy client for Windows built with C#, .NET 10 and WinUI 3.

### Added

- **Master Control**: a wall of 74 live tiles for core status, rates, traffic, the current node and its latency, connections, subscription usage and expiry, DNS, core memory and uptime, and the public exit IP. Tiles can run actions, toggle settings, be reordered by dragging and be pinned or unpinned. The tile editor offers searchable selection, built-in layout templates and saved custom templates.
- **Modes** include Disabled, Standby, Rule takeover and Full takeover. Transparent proxy (TUN) runs through the Mihomo Windows service. When the service is not deployed, takeover uses the Windows system proxy.
- **Recovery**: exiting restores the system proxy that Clash# owns, a recovery process restores it after a crash, leftovers are cleared at the next launch or at sign-in, and the service restarts the core within limits when it stops unexpectedly.
- **Startup checks and Windows integration**: checks for an external mihomo process, occupied ports, an enabled manual proxy and other TUN or VPN adapters, with safe fixes. Separate diagnoses and reversible fixes for WSL, terminals and Microsoft Store apps.
- **Windows notifications** with a master switch and three levels, subscription expiry and quota reminders, and failure notices that carry the same reason and support code as the page.
- **Notification-area icon** with a native menu whose items and order are configurable, and an optional colored status indicator.
- **Profiles, subscriptions and nodes**: import from a subscription URL or a file, profile version history, automatic subscription updates, proxy-group selection, latency tests, rules, active connections and logs.
- Paste a Clash, Clash Verge or Clash Nyanpasu `install-config` link to review its address and optional name before downloading. The Links page shows when the next automatic check is due and recognizes usage counters from object storage providers.
- Pin the current member of a latency-test or failover group, or return it to automatic selection. The Nodes page distinguishes a saved pin from the current route. Update the app and its Windows service together to use IPC version 5.
- **Triggers** that run an ordered list of actions once all of their conditions are met, with the time each trigger last ran.
- **Local MCP server** for agents. It is off by default, listens only on the loopback address, requires a token and grants each permission through its own switch.
- **Setup.exe** installs, repairs, updates and removes the standalone edition of Clash# and its optional Mihomo service. Setup configures package trust automatically. Uninstall removes unneeded certificates added by Setup by default. You can keep them instead. The transaction journal preserves this choice across interruptions. Fresh removals require confirmation after a warning about local data.
- **Data portability**: export and import of settings, optionally with proxy configurations and subscriptions; log export as an SQLite database; long-term statistics for traffic, connections, node health and rule hits, with a cleanup preview. Raw connection records are kept for 90 days.
- **Mainland China display options** for region names, flags and a small set of masked terms. They change only what the interface displays.
- **Eight interface languages**, switched instantly: English, Simplified Chinese, Traditional Chinese, French, German, Russian, Korean and Persian, with right-to-left layout for Persian. Numbers, units and dates follow the Windows regional format.
- **Distribution and updates** use the standalone installer only. The About page checks GitHub Releases for new versions. Extract the full ZIP and run the new `Setup.exe` to update.

### Fixed

- A subscription refresh keeps open connections when the final configuration and verified network state are unchanged. Partial downloads and updates that remove a working default proxy route leave the previous configuration in place.
- Automatic updates respect `Retry-After` on HTTP 429 and 503 responses for up to 24 hours. Renaming a subscription preserves its retry delay. A damaged catalog that Windows cannot move aside is protected from subsequent writes.
- Refreshing the node list retains live provider members. Latency warnings no longer replace the core status, and results from a previous configuration or provider version are discarded.
- Full takeover can select an exit from a provider when a direct route is listed first or an automatic group is still checking its members. Explicit saved selections are preserved.
- A timeout affects only the node being measured. Service probes share the command pipe one at a time. The tray reads measurements from the selected profile without creating empty traffic records.
- Startup offers to set aside unreadable data when the current pointer or repository cannot be opened. A failed final log write no longer blocks data removal.
- Uninstall checks for both WinINet proxy ownership and other network changes before removing the current user's package, including after an account handoff.
- A full backup import replaces the old profile set. Settings-only imports keep it. Uncommitted history is excluded.
- Terminal and WSL repairs retain local proxy exclusions and restore the original Windows environment variable types. Changes made later by other applications are preserved.
- Startup detects a missing runtime manifest when generated files remain. Import rejects ambiguous XML sections before confirmation.
- The update checker discards conflicting cache validators. Large text users can scroll the first-link prompt and select tiles in the editor.
- Startup checks and TUN takeover now distinguish an undeployed service, a stopped host, and an incompatible IPC protocol version, avoiding unexpected elevation prompts when upgrading from an older service.
- TUN proxy-provider refresh schedules hydrate automatically after app restarts, expand YAML merge keys safely before service validation, apply exponential backoff with clock-rollback protection, and avoid blocking healthy providers when another source fails.
- Route-loss protection evaluates `sub-rules` and static/inlined provider filters (`filter`, `exclude-filter`, `exclude-type`).
- Overdue subscription, TUN provider, and trigger schedules wake promptly after Windows sleep/wake or network changes; HTTP connection pools recycle cleanly; the service child restart budget resets after sustained healthy uptime.
- Profile activation and subscription import surface specific localized failure reasons and stable support codes; terminal trigger execution history is bounded automatically; AppX deployment tolerates shared-framework async removal races.

### Security

- Updated YamlDotNet to 18.1.2. Import limits merge work and expanded YAML size. Local file providers require explicit selection. You can add files from separate folders in several steps.
- Removed automatic LAN portal discovery and address-specific proxy exceptions. Subscription redirects reject HTTPS downgrades and local cross-origin targets. A configured system proxy resolves remote names on proxied connections.
- The service retains its named pipe between requests and checks the client package or an elevated administrator token. It reads bounded, single-link configuration files through verified handles. Proxy provider nodes pass the same service checks as inline nodes.
- Offline GeoData uses DB-IP Lite and v2fly domain-list-community. Compressed inputs and expanded files are checked against their pinned hashes.
- MCP tokens are encrypted with Windows data protection. The copied MCP client configuration is excluded from clipboard history and cloud sync.
- The bundled mihomo core is scanned with `govulncheck` before release, NuGet dependencies are audited on every build, and the package ships a CycloneDX software bill of materials with the third-party notices.

### Known limitations

- Transparent proxy uses verified inline snapshots of supported remote YAML proxy lists, refreshed manually from the Nodes page or automatically on the periodic schedule (including after app restarts). The lists share a 4 MiB limit and a 30-second deadline. Encrypted lists and custom download proxies require system proxy mode.
- In GeoData mode the bundled IP lists cover countries, territories, private ranges and selected operators. Profiles that refer to `GEOIP,CLOUDFRONT` or `GEOIP,TOR` need a separate rule source for those networks.
- The release is signed with a long-lived self-signed certificate, so the administrator prompt shows an unknown publisher. Verify the download as described in [SECURITY.md](./SECURITY.md#verifying-a-download).
- Clash# is designed for one interactive user per computer and does not isolate traffic between several signed-in users.
- Internal test packages and CI packages use a different signing identity and cannot be upgraded in place. Back up your data, uninstall them with their own `Setup.exe`, then install the release.
- In Persian, the window title bar stays left-to-right so that its content matches the system caption buttons.
