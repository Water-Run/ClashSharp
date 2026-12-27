namespace ClashSharp.Distribution;

/// <summary>Compile-time edition of the application, independent of user settings or network input.</summary>
public static class AppDistribution
{
    /// <summary>Whether Windows services this edition through the Store or its isolated test package.</summary>
    public static bool IsStore
    {
        get
        {
#if CLASHSHARP_STORE || CLASHSHARP_STORE_PREVIEW
            return true;
#else
            return false;
#endif
        }
    }

    /// <summary>Whether the package is reserved solely for local Store qualification.</summary>
    public static bool IsStorePreview
    {
        get
        {
#if CLASHSHARP_STORE_PREVIEW
            return true;
#else
            return false;
#endif
        }
    }

    /// <summary>The Store identity this build expects, or null for installer-managed installations.</summary>
    public static StoreProduct? StoreIdentity => IsStorePreview
        ? MicrosoftStoreCatalog.Current.Preview
        : IsStore ? MicrosoftStoreCatalog.Current.Product ?? throw new InvalidDataException() : null;
}
