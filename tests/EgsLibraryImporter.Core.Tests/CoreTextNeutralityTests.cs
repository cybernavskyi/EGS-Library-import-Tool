using System.Runtime.CompilerServices;

namespace EgsLibraryImporter.Core.Tests;

public sealed class CoreTextNeutralityTests
{
    private static readonly string[] ForbiddenCommands =
    [
        "egsli recover",
        "egsli scan",
        "egsli backups",
        "egsli rollback",
        "egsli cleanup",
        "egsli import",
        "egsli verify",
    ];

    [Fact]
    public void CoreSources_DoNotMentionConsoleCommands()
    {
        var coreDirectory = CoreSourceDirectory();
        var separators = new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar };
        var files = Directory.EnumerateFiles(coreDirectory, "*.cs", SearchOption.AllDirectories)
            .Where(f => !Path.GetRelativePath(coreDirectory, f).Split(separators).Any(p => p is "bin" or "obj"))
            .ToList();
        Assert.True(files.Count > 20, "too few Core sources found: " + files.Count);

        foreach (var file in files)
        {
            var text = File.ReadAllText(file);
            foreach (var command in ForbiddenCommands)
            {
                Assert.False(text.Contains(command, StringComparison.Ordinal), $"{file} mentions the console command '{command}'");
            }
        }
    }

    private static string CoreSourceDirectory([CallerFilePath] string thisFile = "")
    {
        var testsProject = Path.GetDirectoryName(thisFile)!;
        var repo = Path.GetDirectoryName(Path.GetDirectoryName(testsProject))!;
        var path = Path.Combine(repo, "src", "EgsLibraryImporter.Core");
        Assert.True(Directory.Exists(path), "Core sources not found at " + path);
        return path;
    }
}
