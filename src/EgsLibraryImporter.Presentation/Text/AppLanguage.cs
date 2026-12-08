using System.Globalization;

namespace EgsLibraryImporter.Presentation.Text;

/// <summary>Supported interface languages. English is the fallback for any non-Russian, non-Ukrainian system.</summary>
public enum AppLanguage
{
    En,
    Ru,
    Uk,
}

/// <summary>Detection, parsing and culture lookup for <see cref="AppLanguage"/>.</summary>
public static class AppLanguages
{
    private static readonly CultureInfo EnCulture = CultureInfo.GetCultureInfo("en-US");
    private static readonly CultureInfo RuCulture = CultureInfo.GetCultureInfo("ru-RU");
    private static readonly CultureInfo UkCulture = CultureInfo.GetCultureInfo("uk-UA");

    public static AppLanguage DetectFromCulture(CultureInfo? uiCulture)
    {
        var iso = uiCulture?.TwoLetterISOLanguageName;
        if (string.Equals(iso, "ru", StringComparison.OrdinalIgnoreCase))
        {
            return AppLanguage.Ru;
        }

        if (string.Equals(iso, "uk", StringComparison.OrdinalIgnoreCase))
        {
            return AppLanguage.Uk;
        }

        return AppLanguage.En;
    }

    public static bool TryParse(string? code, out AppLanguage language)
    {
        var trimmed = code?.Trim();
        if (string.Equals(trimmed, "en", StringComparison.OrdinalIgnoreCase))
        {
            language = AppLanguage.En;
            return true;
        }

        if (string.Equals(trimmed, "ru", StringComparison.OrdinalIgnoreCase))
        {
            language = AppLanguage.Ru;
            return true;
        }

        if (string.Equals(trimmed, "uk", StringComparison.OrdinalIgnoreCase))
        {
            language = AppLanguage.Uk;
            return true;
        }

        language = AppLanguage.En;
        return false;
    }

    public static string ToCode(AppLanguage language) => language switch
    {
        AppLanguage.Ru => "ru",
        AppLanguage.Uk => "uk",
        _ => "en",
    };

    public static string ShortCode(AppLanguage language) => language switch
    {
        AppLanguage.Ru => "RU",
        AppLanguage.Uk => "UA",
        _ => "EN",
    };

    public static CultureInfo GetCulture(AppLanguage language) => language switch
    {
        AppLanguage.Ru => RuCulture,
        AppLanguage.Uk => UkCulture,
        _ => EnCulture,
    };

    /// <summary>Resolves active language with strict priority: CLI --lang → saved settings → system UI culture.</summary>
    public static AppLanguage Resolve(string? cliCode, string? savedCode, CultureInfo? systemUiCulture)
    {
        if (TryParse(cliCode, out var fromCli))
        {
            return fromCli;
        }

        if (TryParse(savedCode, out var fromSaved))
        {
            return fromSaved;
        }

        return DetectFromCulture(systemUiCulture);
    }

    public static AppLanguage Resolve(string? explicitCode, CultureInfo? systemUiCulture) =>
        Resolve(explicitCode, null, systemUiCulture);
}
