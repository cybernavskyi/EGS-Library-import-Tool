using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using EgsLibraryImporter.Core.Importing;

namespace EgsLibraryImporter.Core.Tests.TestSupport;

/// <summary>
/// Compares two <see cref="ImportFixture"/> sandboxes that ran the same scenario (the same fake clock gives the same
/// backup ids and journal times): results as JSON and every folder and file, byte by byte. Only in text files (.egi,
/// .json, .mancpn and their temporary files) the sandbox root is replaced, and in journals the checksums of the registry copy (they cover files
/// that hold the root) are checked against the copies instead of compared.
/// </summary>
internal static partial class SandboxComparison
{
    private static readonly string[] TextExtensions = [".egi", ".json", ".mancpn"];

    private static readonly JsonSerializerOptions ResultJson = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>The result as JSON with the sandbox root replaced.</summary>
    public static string NormalizedJson(ImportFixture fx, object result) =>
        WithoutRoot(fx, JsonSerializer.Serialize(result, result.GetType(), ResultJson));

    public static void AssertSameDisk(ImportFixture expected, ImportFixture actual)
    {
        var a = Disk(expected);
        var b = Disk(actual);
        Assert.Equal(a.Keys, b.Keys);
        Assert.Contains(a.Keys, k => k.EndsWith("journal.json", StringComparison.OrdinalIgnoreCase));
        foreach (var (path, content) in a)
        {
            Assert.True(content.AsSpan().SequenceEqual(b[path]), $"{path} differs");
        }
    }

    private static string WithoutRoot(ImportFixture fx, string text) =>
        text.Replace(fx.Scan.Root.Replace("\\", "\\\\", StringComparison.Ordinal), "<root>", StringComparison.OrdinalIgnoreCase)
            .Replace(fx.Scan.Root, "<root>", StringComparison.OrdinalIgnoreCase);

    /// <summary>Every folder and file of the sandbox: relative path to content.</summary>
    private static SortedDictionary<string, byte[]> Disk(ImportFixture fx)
    {
        var state = new SortedDictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var dir in Directory.EnumerateDirectories(fx.Scan.Root, "*", SearchOption.AllDirectories))
        {
            state[Path.GetRelativePath(fx.Scan.Root, dir) + "\\"] = [];
        }

        foreach (var file in Directory.EnumerateFiles(fx.Scan.Root, "*", SearchOption.AllDirectories))
        {
            var bytes = File.ReadAllBytes(file);
            // A temporary file of the importer (*.egi.egsli-tmp, ...) holds the text of the file it stands for.
            var name = file.EndsWith(DurableFile.TempSuffix, StringComparison.OrdinalIgnoreCase) ? file[..^DurableFile.TempSuffix.Length] : file;
            if (TextExtensions.Contains(Path.GetExtension(name), StringComparer.OrdinalIgnoreCase))
            {
                var text = WithoutRoot(fx, Encoding.UTF8.GetString(bytes));
                if (string.Equals(Path.GetFileName(file), "journal.json", StringComparison.OrdinalIgnoreCase))
                {
                    AssertChecksumsMatchTheCopies(file);
                    text = Sha256Field().Replace(text, "\"sha256\": \"<sha256>\"");
                }

                bytes = Encoding.UTF8.GetBytes(text);
            }

            state[Path.GetRelativePath(fx.Scan.Root, file)] = bytes;
        }

        return state;
    }

    private static void AssertChecksumsMatchTheCopies(string journalPath)
    {
        var journal = ImportJournal.Parse(File.ReadAllBytes(journalPath));
        var copyDir = Path.Combine(Path.GetDirectoryName(journalPath)!, "registry");
        Assert.NotEmpty(journal.BackupFiles);
        foreach (var file in journal.BackupFiles)
        {
            var bytes = File.ReadAllBytes(Path.Combine(copyDir, file.FileName));
            Assert.Equal(file.Length, bytes.Length);
            Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(bytes)), file.Sha256);
        }
    }

    [GeneratedRegex("\"sha256\": \"[0-9a-f]{64}\"", RegexOptions.CultureInvariant)]
    private static partial Regex Sha256Field();
}
