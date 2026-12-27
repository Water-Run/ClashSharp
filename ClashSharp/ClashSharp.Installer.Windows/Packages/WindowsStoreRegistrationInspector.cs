using ClashSharp.Distribution;
using ClashSharp.Installer.Contracts;
using Windows.ApplicationModel;

namespace ClashSharp.Installer.Windows.Packages;

/// <summary>Observes only known Store families. Never selects a package by display name or path.</summary>
internal static class WindowsStoreRegistrationInspector
{
    internal static InstallerStoreRegistration? Inspect(
        IWindowsPackageManagerFacade packages,
        string userSecurityId,
        CancellationToken cancellationToken)
    {
        if (userSecurityId.Length != 0)
        {
            InstallerProtocolValidation.ValidateTargetSid(userSecurityId);
        }

        InstallerStoreRegistration? result = null;
        foreach (StoreProduct product in packages.StoreIdentities)
        {
            cancellationToken.ThrowIfCancellationRequested();
            IReadOnlyList<WindowsPackageRegistration> entries =
                packages.FindPackagesForUser(userSecurityId, product.PackageFamilyName)
                ?? throw InvalidRegistration();
            cancellationToken.ThrowIfCancellationRequested();
            if (entries.Count == 0)
            {
                continue;
            }

            // Resource splits are not independent installations. A stub still belongs to
            // the Store and must not be replaced, even while offline or pending repair.
            WindowsPackageRegistration? primary = null;
            foreach (WindowsPackageRegistration entry in entries)
            {
                if (entry is null || entry.PackageFamilyName != product.PackageFamilyName
                    || entry.Name != product.Name || entry.Publisher != product.Publisher
                    || $"{entry.Name}_{entry.PublisherId}" != product.PackageFamilyName
                    || entry.IsDevelopmentMode || entry.IsFramework || entry.IsOptional)
                {
                    throw InvalidRegistration();
                }
                if (entry.IsResourcePackage || entry.IsBundle)
                {
                    continue;
                }
                if (primary is not null || entry.ResourceId.Length != 0 || entry.Architecture != "x64"
                    || entry.PackageFullName != $"{entry.Name}_{entry.Version}_x64__{entry.PublisherId}")
                {
                    throw InvalidRegistration();
                }

                primary = entry;
            }

            bool preview = product.ProductId is null;
            if (primary is null || (preview
                ? primary.SignatureKind is not (PackageSignatureKind.Developer or PackageSignatureKind.Enterprise)
                : primary.SignatureKind != PackageSignatureKind.Store))
            {
                throw InvalidRegistration();
            }
            InstallerProtocolValidation.ValidatePackageVersion(primary.Version);
            if (result is not null)
            {
                throw new InstallerProtocolException("installer.package.registration_ambiguous");
            }
            result = new(primary.Version, primary.IsHealthy && !primary.IsStub, preview);
        }

        return result;
    }

    internal static void RequireStandalone(IWindowsPackageManagerFacade packages, string userSecurityId, CancellationToken cancellationToken)
    {
        if (Inspect(packages, userSecurityId, cancellationToken) is not null)
        {
            throw new InstallerProtocolException("installer.package.store_managed");
        }
    }

    private static InstallerProtocolException InvalidRegistration() =>
        new("installer.package.store_identity_invalid");
}
