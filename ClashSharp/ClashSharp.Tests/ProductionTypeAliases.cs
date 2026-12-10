extern alias InstallerCore;
extern alias MihomoServiceAssembly;

// The UI also embeds these sources. Exercise the same service and installer assemblies used by the original tests.
global using InstallerStateLayout = InstallerCore::ClashSharp.Installer.Contracts.InstallerStateLayout;
global using MihomoRuntimeAssetException = MihomoServiceAssembly::ClashSharp.MihomoService.MihomoRuntimeAssetException;
global using MihomoServiceConfigurationTrustException = MihomoServiceAssembly::ClashSharp.MihomoService.MihomoServiceConfigurationTrustException;
global using MihomoServiceConfigurationTrustValidator = MihomoServiceAssembly::ClashSharp.MihomoService.MihomoServiceConfigurationTrustValidator;
