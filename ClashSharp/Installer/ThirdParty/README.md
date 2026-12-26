# Pinned attribution inputs

The catalog binds supplemental license documents to exact NuGet package identities and license
declarations. Upstream documents retain their original bytes. The DB-IP attribution is written for this distribution. Git must preserve the pinned line endings.
The Windows SDK RTF is the document resolved from the license URL declared by the SDK packages.
Source license snapshots use commit URLs. The DB-IP attribution links to the dataset publisher. No catalog document is executed.

Normal packages are bound to the checked-in packages.lock.json and restored project graph.
SDK download dependencies have exact content hashes here because they are not all represented
as PackageReference entries in those lock files. NuGet signed-package content hashes differ
from ordinary archive hashes: the generator uses the pinned SDK's NuGet reader and verifies
signed-package integrity before comparing the content hash. The output records both kinds.

Update the catalog when a dependency, license declaration, SDK download, or upstream snapshot
changes. Preserve the original bytes and review the source URL, length, and digest together.
New-ClashSharpThirdPartyNotices performs no download and refuses unknown missing licenses.

Exact package supplements may also list `notices`. Each listed document must be byte-pinned
in this catalog and is linked to that package's inventory entry even when its NuGet archive
already contains the license. Missing, duplicate, or ambiguous supplements are rejected.
MCP SDK 2.2.0 and Microsoft.Extensions.AI.Abstractions 10.8.3 use documents from the exact
repository commits recorded by their NuGet metadata. The full MCP licensing-transition
text and third-party notices are retained rather than replacing them with an SPDX label.
The nine newly resolved Microsoft.Extensions 10.0.10 packages bind to the license at their
recorded dotnet/dotnet commit. Its bytes match the older shared .NET license, while the
separate source entry preserves the new packages' direct provenance.

The generated archive intentionally includes production build dependencies as well as runtime
dependencies. It is an attribution/input inventory, not a claim that every package asset is
distributed. Test-only project dependencies are not included.

## Offline GeoData

IP Geolocation by [DB-IP](https://db-ip.com). The December 2026 editions of
[Country Lite](https://db-ip.com/db/download/ip-to-country-lite) and
[ASN Lite](https://db-ip.com/db/download/ip-to-asn-lite) use
[CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). The packaged attribution
identifies the conversion. Both MMDBs retain the original decompressed bytes.
GeoSite is the unmodified `dlc.dat` from the
[v2fly release](https://github.com/v2fly/domain-list-community/releases/tag/20261225104325).
Its MIT license is pinned to the release commit.

The four compressed inputs in `../GeoDataInputs/` keep builds independent of
monthly download availability. Run `./Tools/Get-ReleaseInputs.ps1 -StageGeoData`
from the repository root. The script verifies the compressed bytes, limits
decompression to the declared length, and checks each final SHA-256. The cache
is under `artifacts/release-inputs/1.0.0/geodata`. Use a fresh `-Destination` when
checking a new snapshot. No Python interpreter is needed for a normal build.

To refresh the data, verify the uncompressed DB-IP downloads against the
publisher's checksums and the domain list against its release digest. Keep the
original MMDB archives. Run the following with Python 3.12 or later on the
Country Lite and ASN Lite CSV archives to regenerate the additional GeoIP format.

```powershell
python -I Tools/Build-GeoIp.py dbip-country-lite-2026-12.csv.gz dbip-asn-lite-2026-12.csv.gz GeoIP.dat
```

The converter omits unassigned `ZZ` ranges and adds a fixed `PRIVATE` list.
It also builds CLOUDFLARE, FACEBOOK, FASTLY, GOOGLE, NETFLIX, TELEGRAM and
TWITTER from reviewed AS numbers. These describe networks, not every service
of a company. The script rejects changed or missing operators. CLOUDFRONT
and TOR are unavailable because an ASN does not uniquely identify either.
Gzip the converted file and the domain list. Record each original uncompressed
SHA-256, the converter hash, the compressed and final file hashes and sizes, the
month, release and commit in `../release-inputs.json`. Update the release-input
file digest and license documents in `catalog.json`. Check both GeoData modes
with the bundled core and run `Test-ThirdPartyNoticesContract.ps1`. The final
MSIX embeds the same notices and CycloneDX inventory as the installer.

## Core source materials

The build additionally emits MIHOMO-SOURCE-MATERIALS.zip from the fixed source-materials.json
contract. It preserves the exact mihomo source commit, vendor and toolchain archives, observed
public CA input, original GPL text and offline compilation script. The package is independently
verified and bound to the bundled executable in payload-provenance.json. This is a pinned
compilation-input archive; it does not claim byte-identical reproduction. Final platform acceptance is recorded separately.
