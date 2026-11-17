extern alias Product;

using Microsoft.UI.Xaml.Markup;

// WinUI's generated caller requires this exact namespace; it is not an authored naming choice.
#pragma warning disable CA1707
namespace ClashSharp.ClashSharp_XamlTypeInfo;
#pragma warning restore CA1707

/// <summary>Forwards generated metadata lookups to the aliased product assembly used by this test executable.</summary>
internal sealed class XamlMetaDataProvider : IXamlMetadataProvider
{
    private readonly Product::ClashSharp.ClashSharp_XamlTypeInfo.XamlMetaDataProvider _product = new();
    public IXamlType GetXamlType(Type type) => _product.GetXamlType(type);
    public IXamlType GetXamlType(string fullName) => _product.GetXamlType(fullName);
    public XmlnsDefinition[] GetXmlnsDefinitions() => _product.GetXmlnsDefinitions();
}
