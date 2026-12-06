using System.Text.RegularExpressions;

namespace EgsLibraryImporter.Core;

/// <summary>Formats of identifiers the importer writes or trusts.</summary>
public static partial class Identifiers
{
    /// <summary>An installation id (manifest / <c>.egi</c> / <c>.mancpn</c> file name): exactly 32 hexadecimal characters.</summary>
    public static bool IsInstallationId(string? value) => value is not null && InstallationIdPattern().IsMatch(value);

    /// <summary>Catalog namespace, item id or app name: 1-64 characters of <c>A-Z a-z 0-9 _ . -</c>.</summary>
    public static bool IsCatalogId(string? value) => value is not null && CatalogIdPattern().IsMatch(value);

    /// <summary>A plain registry file name <c>&lt;32 hex&gt;.egi</c> without any separator.</summary>
    public static bool IsEgiFileName(string? value) =>
        value is not null
        && value.Length == 36
        && value.EndsWith(".egi", StringComparison.OrdinalIgnoreCase)
        && IsInstallationId(value[..32]);

    [GeneratedRegex("^[0-9A-Fa-f]{32}$", RegexOptions.CultureInvariant)]
    private static partial Regex InstallationIdPattern();

    [GeneratedRegex("^[A-Za-z0-9_.-]{1,64}$", RegexOptions.CultureInvariant)]
    private static partial Regex CatalogIdPattern();
}
