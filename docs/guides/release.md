# 正式发布流程

本文说明如何把 `main` 上已验证的提交发布为 GitHub Release。签名证书的生成、保管和构建机准备见[安装器构建说明](../../ClashSharp/Installer/README.md#没有公共-ca-证书时的发行方式)。

**1.0.0 首发只分发独立安装器。** GitHub Release 提供完整 Windows x64 ZIP、校验文件和发布说明。保留 ZIP 内供 `Setup.exe` 安装的 MSIX 和依赖。不要附加商店预览包或提供商店下载入口。Microsoft Store 仅作[技术储备](../reviews/2026-12-27-store-distribution.md)，产品保留、上架与商店签名验收均不在首发范围内。

关于页的更新检查只读取 GitHub 的“最新正式版”：草稿和预发布版本不会出现在用户端，标签必须是 `v` 加三段数字（如 `v1.0.0`）。

## 1. 发布前检查

1. `main` 上待发布提交的[完整 CI](https://github.com/Water-Run/ClashSharp/actions/workflows/ci.yml) 通过，[CodeQL](https://github.com/Water-Run/ClashSharp/actions/workflows/codeql.yml) 和[定期安全审计](https://github.com/Water-Run/ClashSharp/actions/workflows/security-audit.yml) 没有未处理的结果。
2. 单独扫描内置内核：`gh workflow run release-preflight.yml --ref main -f security_only=true`，等待运行通过。
3. 对照[独立版发布缺口](../reviews/2026-12-27-release-gaps.md)、[候选验收记录](../reviews/2026-12-27-release-gates.md)和[跨版本维护演练](../reviews/2026-12-27-installer-upgrade.md)，用长期签名身份构建的包完成剩余真机验收。重点复查内核和 TUN 的恢复、升级后的协议兼容、卸载清理及共享运行库。结果记入[执行账本](../reviews/1.0.0-execution-ledger.md)。

## 2. 定版

1. 把 [CHANGELOG.md](../../CHANGELOG.md) 中本版本的标题从 `## [x.y.z] - Unreleased` 改为发布日期 `## [x.y.z] - YYYY-MM-DD`，补全条目。
2. 确认 [`Directory.Build.props`](../../Directory.Build.props) 的 `VersionPrefix` 等于 `x.y.z`。
3. 提交、推送并等待完整 CI 通过。CI 中的 `eng/Test-ReleaseNotesContract.ps1` 会检查该版本的段落存在且格式正确。

## 3. 构建正式包

在受控构建机上检出定版提交，工作区保持干净，然后按安装器构建说明准备输入并运行：

```powershell
./ClashSharp/Installer/build.ps1 -PinnedSelfSignedRelease
```

产物位于 `artifacts/installer/release/`。`Setup.exe` 的产品版本形如 `x.y.z+<完整提交>`，后续步骤以它为准。

## 4. 生成发布文件

```powershell
./Tools/New-ReleaseBundle.ps1 -OutputDirectory D:\release\x.y.z
```

脚本不构建、不签名、不安装，依次检查：

- 发行目录恰好包含 `Setup.exe`、`LICENSE`、`README.md`、`payload/`、`licenses/` 和 `metadata/`，没有开发版标记，所有路径都不是重解析点；
- `Setup.exe` 由长期发行证书签名并带有 RFC3161 时间戳，`metadata/Setup.exe.sha256` 与实际摘要一致；
- `Setup.exe` 中的版本等于 `VersionPrefix`，`LICENSE` 和随包 `README.md` 与构建提交中的文件一致；
- `Setup.exe --verify-payload` 只读核对相邻载荷，包版本为 `x.y.z.0`；
- 构建提交中的 CHANGELOG 有该版本的已定版段落。

输出目录包含：

| 文件 | 用途 |
| --- | --- |
| `ClashSharp-x.y.z-win-x64.zip` | 发布资产。条目顺序和时间戳固定，写入后逐项回读核对长度与摘要 |
| `SHA256SUMS.txt` | 发布资产的 SHA-256 |
| `RELEASE-NOTES.md` | CHANGELOG 中该版本的段落，加上摘要、签名者和构建提交；相对链接改写为指向构建提交 |
| `release-bundle.json` | 版本、标签、构建提交、摘要和载荷核对结果的回执 |

文件名不用 `Clash#`：GitHub 会改写资产文件名中的 `#` 等特殊字符。

需要演练时加 `-AllowUnreleasedNotes`，它改为读取工作区的 CHANGELOG 并接受尚未定版的段落，不能与 `-PublishDraft` 同用。

## 5. 创建草稿并发布

```powershell
./Tools/New-ReleaseBundle.ps1 -OutputDirectory D:\release\x.y.z-draft -PublishDraft
```

脚本另外核对构建提交已在远端 `main` 上。查询标签必须明确返回 404，还要成功读完当前账号可见的发行列表并排除同标签草稿。权限、网络或限流错误会中止创建。通过后，GitHub CLI 创建草稿 Release 并上传 ZIP 和 `SHA256SUMS.txt`，发布时才在构建提交上创建标签。

单独运行 `./eng/Test-ReleaseNotesContract.ps1` 可离线模拟发布前检查、草稿参数和错误分支，不需要 GitHub 凭据，也不会提交任何发布请求。

在网页上核对草稿的说明、资产和目标提交后，手动点击发布。发布后，按 [SECURITY.md](../../SECURITY.md#verifying-a-download) 的步骤下载一次资产，核对摘要和签名者。

## 6. 发布之后

1. 在 CHANGELOG 顶部新增下一版本的 `## [x.y.z] - Unreleased` 段落。
2. 同时修改 `Directory.Build.props` 的 `VersionPrefix`、`AssemblyVersion`、`FileVersion` 和 `ClashSharp/ClashSharp/Package.appxmanifest` 的包版本，`AppResourcePackagingTests` 要求四者一致。
3. 同步更新 `ClashSharp/Installer/release-inputs.json`、`source-materials.json`、`ThirdParty/catalog.json` 及其中的输入摘要。核对 `Tools/Get-ReleaseInputs.ps1`、`Get-MihomoSourceMaterials.ps1`、`ClashSharp/Installer/build.ps1`、`ThirdPartyNotices.psm1` 和 `SourceMaterials.psm1` 的版本与缓存路径。
4. 检查 `eng/ProductCiRun.psm1`、`ProductCiArtifacts.psm1`、安装器的 `Candidate*.psm1`、`Tools/Invoke-CandidateInstallationAudit.ps1`、升级演练脚本及 `.github/workflows/` 内的版本和包文件名。用 `git grep -n -F '1.0.0' -- Tools eng ClashSharp/Installer .github/workflows` 复查当前版本的引用，保留历史测试样例。重跑打包契约和升级演练。
5. 在执行账本中记录发布提交、资产摘要和 Release 链接。
