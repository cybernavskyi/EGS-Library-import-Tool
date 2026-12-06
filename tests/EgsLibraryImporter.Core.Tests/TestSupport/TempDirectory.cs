namespace EgsLibraryImporter.Core.Tests.TestSupport;

/// <summary>
/// Unique folder under <c>%TEMP%\egsli-tests</c>. Dispose removes only this folder, and only when it
/// really lies under that base folder.
/// </summary>
internal sealed class TempDirectory : IDisposable
{
    public TempDirectory()
    {
        // Real case of the temp folder on disk, so paths built here compare equal to paths the scanner reads back.
        var basePath = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "egsli-tests"));
        Directory.CreateDirectory(basePath);
        BasePath = NativePath.Canonicalize(basePath);
        Path = System.IO.Path.Combine(BasePath, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string BasePath { get; }

    public string Path { get; }

    public string Combine(params string[] parts)
    {
        var all = new string[parts.Length + 1];
        all[0] = Path;
        parts.CopyTo(all, 1);
        return System.IO.Path.Combine(all);
    }

    public void Dispose()
    {
        var full = System.IO.Path.GetFullPath(Path);
        var isOwnFolder = full.StartsWith(BasePath + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                          && System.IO.Path.GetFileName(full).Length == 32;
        if (!isOwnFolder || !Directory.Exists(full))
        {
            return;
        }

        // Removing a junction can leave its parent "not empty" for a moment: retry a few times.
        for (var attempt = 0; attempt < 5 && Directory.Exists(full); attempt++)
        {
            try
            {
                Directory.Delete(full, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Leftovers in the temp folder are harmless; try again shortly.
                Thread.Sleep(100);
            }
        }
    }
}
