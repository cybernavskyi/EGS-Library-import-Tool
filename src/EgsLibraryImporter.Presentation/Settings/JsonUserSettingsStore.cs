using System.Globalization;
using System.Security;
using System.Text.Json;

namespace EgsLibraryImporter.Presentation.Settings;

/// <summary>
/// Settings in a small JSON file: <c>{"version":1,"scanFolders":["D:\\Games"]}</c>. A missing file gives the defaults;
/// a damaged or unreadable file gives the defaults and is left untouched until the next save. Saving writes a
/// temporary file next to it and then replaces the file, so a crash never leaves a half-written file.
/// </summary>
public sealed class JsonUserSettingsStore : IUserSettingsStore
{
    public const int CurrentVersion = 1;

    /// <summary>Largest settings file that is read (a real one is well under 1 KB).</summary>
    public const int MaxFileSize = 1024 * 1024;

    /// <summary>Most folders that are read from the file.</summary>
    public const int MaxFolders = 1000;

    public const string TempSuffix = ".tmp";

    public JsonUserSettingsStore(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        FilePath = Path.GetFullPath(filePath);
    }

    public string FilePath { get; }

    public string TempFilePath => FilePath + TempSuffix;

    public SettingsLoadResult Load()
    {
        byte[] bytes;
        try
        {
            if (!File.Exists(FilePath))
            {
                return new SettingsLoadResult(UserSettings.Default, SettingsLoadStatus.NotFound);
            }

            using var stream = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length > MaxFileSize)
            {
                return Corrupt(string.Create(CultureInfo.InvariantCulture, $"The settings file is larger than {MaxFileSize} bytes."));
            }

            bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return new SettingsLoadResult(UserSettings.Default, SettingsLoadStatus.NotFound);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException or NotSupportedException or ArgumentException)
        {
            return new SettingsLoadResult(UserSettings.Default, SettingsLoadStatus.Unreadable, ex.Message);
        }

        try
        {
            return new SettingsLoadResult(Parse(bytes), SettingsLoadStatus.Loaded);
        }
        catch (JsonException ex)
        {
            return Corrupt("The settings file is not valid: " + ex.Message);
        }
        catch (Exception ex) when (ex is FormatException or InvalidOperationException)
        {
            // InvalidOperationException: a string with an invalid escaped surrogate.
            return Corrupt(ex.Message);
        }
    }

    public SettingsSaveResult Save(UserSettings settings)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(settings);
            var directory = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var bytes = Serialize(settings);
            using (var stream = new FileStream(TempFilePath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }

            File.Move(TempFilePath, FilePath, overwrite: true);
            return SettingsSaveResult.Success;
        }
        catch (Exception ex)
        {
            // Any failure (file system, or text that cannot be written as JSON) is a failed save, never an exception.
            return new SettingsSaveResult(false, ex.GetType().Name + ": " + ex.Message);
        }
    }

    /// <exception cref="InvalidOperationException">
    /// A folder is not valid UTF-16 (a lone surrogate). The JSON writer would escape it, but the file could then not be
    /// read back and the whole list would be lost on the next start, so such settings are not written at all.
    /// </exception>
    internal static byte[] Serialize(UserSettings settings)
    {
        foreach (var folder in settings.ScanFolders)
        {
            if (!IsValidUtf16(folder))
            {
                throw new InvalidOperationException("A folder path holds invalid UTF-16 text (a lone surrogate) and cannot be saved.");
            }
        }

        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("version", CurrentVersion);
            writer.WriteStartArray("scanFolders");
            foreach (var folder in settings.ScanFolders)
            {
                writer.WriteStringValue(folder);
            }

            writer.WriteEndArray();
            if (Text.AppLanguages.TryParse(settings.Language, out var parsedLang))
            {
                writer.WriteString("language", Text.AppLanguages.ToCode(parsedLang));
            }

            writer.WriteEndObject();
        }

        return buffer.ToArray();
    }

    /// <exception cref="JsonException">Not JSON.</exception>
    /// <exception cref="FormatException">JSON of an unexpected shape or version.</exception>
    internal static UserSettings Parse(ReadOnlyMemory<byte> bytes)
    {
        ReadOnlySpan<byte> bom = [0xEF, 0xBB, 0xBF];
        if (bytes.Span.StartsWith(bom))
        {
            bytes = bytes[bom.Length..];
        }

        using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 8 });
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new FormatException("The settings file does not hold a JSON object.");
        }

        if (!root.TryGetProperty("version", out var version)
            || version.ValueKind != JsonValueKind.Number
            || !version.TryGetInt32(out var number)
            || number != CurrentVersion)
        {
            throw new FormatException("The settings file has a missing or unsupported version.");
        }

        var folders = new List<string>();
        if (root.TryGetProperty("scanFolders", out var list))
        {
            if (list.ValueKind != JsonValueKind.Array)
            {
                throw new FormatException("'scanFolders' is not a list.");
            }

            foreach (var item in list.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.String)
                {
                    throw new FormatException("'scanFolders' holds a value that is not text.");
                }

                var text = item.GetString();
                if (!string.IsNullOrWhiteSpace(text) && folders.Count < MaxFolders)
                {
                    folders.Add(text.Trim());
                }
            }
        }

        string? language = null;
        if (root.TryGetProperty("language", out var langProp) && langProp.ValueKind == JsonValueKind.String)
        {
            var raw = langProp.GetString();
            if (Text.AppLanguages.TryParse(raw, out var parsed))
            {
                language = Text.AppLanguages.ToCode(parsed);
            }
        }

        return new UserSettings { ScanFolders = folders, Language = language };
    }

    private static bool IsValidUtf16(string? text)
    {
        if (text is null)
        {
            return false;
        }

        for (var i = 0; i < text.Length; i++)
        {
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                i++;
            }
            else if (char.IsSurrogate(text[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static SettingsLoadResult Corrupt(string error) =>
        new(UserSettings.Default, SettingsLoadStatus.Corrupt, error);
}
