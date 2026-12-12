# Native dialog probe

This developer-only WinUI executable links the production dialog coordinator, native
host, layout policy, startup dialog, and its display models. It is not part of the
product or installer payload.

Build on the pinned Windows SDK/.NET environment:

```powershell
dotnet build ClashSharp/ClashSharp/ClashSharp.csproj -c Release -p:Platform=x64
dotnet build ClashSharp/ClashSharp.DialogProbe/ClashSharp.DialogProbe.csproj `
    -c Release -p:Platform=x64 -o artifacts/dialog-native-probe
./ClashSharp/SandboxTest/Run-DialogProbe.ps1 `
    -ProbeDirectory (Join-Path $PWD 'artifacts/dialog-native-probe')
```

The runner creates the exact developer executable suspended on an unselected private
Windows desktop. The WinUI thread verifies its desktop before opening test windows and
reports the actual name. It never switches the user's desktop, installs the
product, or starts a Sandbox viewer. The probe checks that a startup dialog exceeds a 320×240 owner,
stays inside its monitor work area, keeps native modality, closes and reopens,
propagates cancellation and presentation changes, and leaves no owned window after
owner shutdown. It uses application APIs and never injects keyboard or mouse input.
Results, executable/assembly hashes, and owned-process cleanup receipts are stored under
`artifacts/validation/dialog-probes/`.

The import-page checks use the compiled production ViewModels and authored page markup,
an isolated catalog, and the application's resource dictionary. They render progress,
failure with retained input and retry, and success at 520, 720 and 1000 DIP, plus a dark
theme result. Page event handlers are stripped when loading the markup; these checks do
not exercise the installed executable, file pickers, page code-behind or service activation.
The ordinary page-operation tests cover command lifetime and cancellation separately.

The list-viewport check renders the production Profiles markup with 200 isolated profiles in an
800×552 DIP content area, the client area of the 800×600 minimum window below its title bar; the
navigation pane is not modeled. It records the visible list height and rows while idle and while an
import shows progress, requires at least 3.5 and 3.0 visible rows (measured 4.0 and 3.6), and requires the last profile to be
fully inside the list after scrolling to it. It also checks the adaptive arrangement: a short window drops the
subtitle, joins the name and import action to the address row only when at least 700 DIP wide, and a 1000×800
window, where the work area allows it, restores the regular layout (`regularLayoutChecked` records whether it could).

The tile-automation check hosts a switch tile and a readout tile in the production `MasterInfoTileGridView`
and queries their WinUI automation peers: only the switch tile reports the Toggle pattern, its state follows the
tile, and Toggle runs the tile's own command.

The tile-layout check opens a private WinUI window with the production preset picker and drag preview.
It verifies that localization preserves the selection and typed name, that the preview follows the
pointer anchor, and that clearing a settling animation releases it for reuse. Physical pointer capture,
edge scrolling and dropping outside the window require manual interaction.

The settings modal check switches the owner language with both destructive confirmations open
in turn and verifies their warning, buttons and safe default. It edits synthetic URLs, checks
the invalid-address error, restores draft defaults and exercises both Save and page cancellation.
The probe uses a recording save callback and sends no network requests.

The live language check hosts the production navigation item, settings title, language selector
and replacement warning from the two XAML files. With a reset confirmation open, it switches
from English to Persian and then Simplified Chinese. It checks the control bindings, owner and
dialog reading direction, and Cancel as the default before projecting the newly committed
selection. The settings store is in memory. The full import and reset transactions run separately
in `ProductionDataGenerationTests.PageImportAndReset_PublishShellAndActiveSettingsTextInTheSameLanguageEvent`.

The close confirmation check exercises the production prompt after a failed label lookup, then
dismisses, cancels and confirms it on separate attempts. Each attempt rejects three duplicate
requests and returns focus to the owner. It does not issue an application exit or send Alt+F4.

The proxy selection check uses the Proxies page markup and production selection queue. It changes
the native selector from A to B and back to A while the first write waits, then checks that a
rejected change to B restores A in a newly bound row. The simulated controller records requests
without changing the machine's proxy or contacting a provider.

The Connections viewport check renders the production Connections markup with 200 isolated connections in
the same 800×552 DIP area and requires at least 3.0 visible rows (measured 3.46) with the last connection
fully reachable. Text scaling is not modeled.

The Triggers viewport check loads 60 triggers through the production Triggers markup and ViewModel in the same
area and requires the last trigger to be fully reachable after scrolling to it and fewer containers than triggers
to be realized, proving the list virtualizes.
`ProductAssemblyPath` can point to an explicitly built product assembly; the default is
the normal Release x64 output. A plain assembly reference avoids merging two executable
PRI resource maps. The metadata forwarder is limited to this test executable.

An explicitly authorized local check can additionally set `CLASHSHARP_VALIDATION_CATALOG_PATH`,
`CLASHSHARP_VALIDATION_CORE_PATH` and `CLASHSHARP_VALIDATION_ASSETS_PATH`. It reads the selected
catalog without changing it, recovers through a deliberately refused loopback proxy, applies
the production runtime overlay and invokes the real native validator in a disposable directory.
Its report contains counts and assembly hashes, never a live URL, YAML or native exception text.
This optional live-provider check is not required or represented as executed in CI.
