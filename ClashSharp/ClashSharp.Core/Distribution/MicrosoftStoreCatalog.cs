using System.Text.Json;
using System.Text.Json.Serialization;
using ClashSharp.Packaging;

namespace ClashSharp.Distribution;

/// <summary>Package identities shipped inside the signed binaries. No adjacent files or URLs are trusted.</summary>
/// <param name="SchemaVersion">Format of the embedded distribution contract.</param>
/// <param name="Preview">Local test identity, never used for a public listing.</param>
/// <param name="Product">Reserved Partner Center identity, absent before reservation.</param>
public sealed record MicrosoftStoreCatalog(int SchemaVersion, StoreProduct Preview, StoreProduct? Product)
{
    private static readonly Lazy<MicrosoftStoreCatalog> Embedded = new(() =>
    {
        string name = AppDistribution.IsStorePreview ? "ClashSharp.StorePreview.MicrosoftStore.json"
            : AppDistribution.IsStore ? "ClashSharp.Store.MicrosoftStore.json" : "ClashSharp.MicrosoftStore.json";
        using Stream resource = typeof(MicrosoftStoreCatalog).Assembly
            .GetManifestResourceStream(name) ?? throw new InvalidDataException();
        return Read(resource);
    });

    /// <summary>Gets the immutable catalog compiled into this build.</summary>
    public static MicrosoftStoreCatalog Current => Embedded.Value;

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 4,
    };

    /// <summary>Parses a complete, bounded-structure catalog and validates its channel separation.</summary>
    public static MicrosoftStoreCatalog Read(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        MicrosoftStoreCatalog catalog = JsonSerializer.Deserialize<MicrosoftStoreCatalog>(stream, Options)
            ?? throw new InvalidDataException();
        if (catalog.SchemaVersion != 1
            || !catalog.Preview.IsValid(preview: true)
            || catalog.Preview.Name != "WaterRun.ClashSharp.StorePreview"
            || catalog.Preview.Publisher != "CN=ClashSharp Store Preview"
            || catalog.Product is { } product && (!product.IsValid(preview: false)
                || product.Name.Equals(catalog.Preview.Name, StringComparison.OrdinalIgnoreCase)
                || product.Publisher.Equals(catalog.Preview.Publisher, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidDataException();
        }

        return catalog;
    }
}

/// <summary>Partner Center values used to identify, package and open the Store edition.</summary>
/// <param name="Name">Package Identity Name.</param>
/// <param name="Publisher">Package Identity Publisher.</param>
/// <param name="PublisherDisplayName">Publisher display name from the reservation.</param>
/// <param name="PackageFamilyName">Exact Windows package family including the publisher suffix.</param>
/// <param name="ProductId">Store product ID, absent for local previews.</param>
/// <param name="Published">Whether the public listing has been approved and verified.</param>
public sealed record StoreProduct(
    string Name,
    string Publisher,
    string PublisherDisplayName,
    string PackageFamilyName,
    string? ProductId,
    bool Published)
{
    /// <summary>Gets a verified, fixed-host public URL only after listing activation.</summary>
    [JsonIgnore]
    public Uri? Listing => Published && IsProductId(ProductId)
        ? new Uri($"https://apps.microsoft.com/detail/{ProductId}") : null;

    /// <summary>Gets the native Store product page URI for a published listing.</summary>
    [JsonIgnore]
    public Uri? StoreUri => Listing is null ? null : new Uri($"ms-windows-store://pdp/?ProductId={ProductId}");

    internal bool IsValid(bool preview) =>
        Name.Length is >= 3 and <= 50
        && Name.All(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '-')
        && !Name.Equals("67dc1dc3-13fd-46c5-84f4-2932d94b566f", StringComparison.OrdinalIgnoreCase)
        && Publisher.StartsWith("CN=", StringComparison.Ordinal) && Publisher.Length is > 3 and <= 512
        && Publisher == Publisher.Trim() && !Publisher.Any(char.IsControl)
        && PublisherDisplayName.Length is >= 1 and <= 256
        && PublisherDisplayName == PublisherDisplayName.Trim() && !PublisherDisplayName.Any(char.IsControl)
        && PackageFamilyName.Length == Name.Length + 14
        && PackageFamilyName == Name + "_" + PackagePublisherIdentity.DerivePublisherId(Publisher)
        && (preview ? ProductId is null && !Published : IsProductId(ProductId));

    private static bool IsProductId(string? id) => id is { Length: 12 } &&
        id.All(character => char.IsAsciiDigit(character) || char.IsAsciiLetterUpper(character));
}
