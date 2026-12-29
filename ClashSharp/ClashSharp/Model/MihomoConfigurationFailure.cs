using System;

namespace ClashSharp.Model;

/// <summary>Categorizes YAML and profile-shape rejections while keeping exact <see cref="ArgumentException"/> semantics.</summary>
internal enum MihomoConfigurationFailureKind
{
    /// <summary>The text is not valid single-document root-mapping Mihomo YAML.</summary>
    YamlSyntax = 1,

    /// <summary>The text is valid YAML but lacks recognizable Clash/Mihomo configuration sections.</summary>
    ProfileShape = 2,
}

/// <summary>Creates and inspects categorized <see cref="ArgumentException"/> instances without changing their runtime type.</summary>
internal static class MihomoConfigurationFailure
{
    private const string KindDataKey = "ClashSharp.ConfigurationFailureKind";

    internal static ArgumentException CreateYamlSyntaxException(
        string message,
        string? paramName,
        Exception? innerException = null) =>
        Tag(new ArgumentException(message, paramName, innerException), MihomoConfigurationFailureKind.YamlSyntax);

    internal static ArgumentException CreateProfileShapeException(
        string message,
        string? paramName) =>
        Tag(new ArgumentException(message, paramName), MihomoConfigurationFailureKind.ProfileShape);

    internal static bool TryGetKind(Exception exception, out MihomoConfigurationFailureKind kind)
    {
        ArgumentNullException.ThrowIfNull(exception);
        if (exception.Data[KindDataKey] is MihomoConfigurationFailureKind value
            && Enum.IsDefined(value))
        {
            kind = value;
            return true;
        }

        kind = default;
        return false;
    }

    private static ArgumentException Tag(ArgumentException exception, MihomoConfigurationFailureKind kind)
    {
        exception.Data[KindDataKey] = kind;
        return exception;
    }
}
