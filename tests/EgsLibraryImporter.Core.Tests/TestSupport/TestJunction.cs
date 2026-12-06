using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace EgsLibraryImporter.Core.Tests.TestSupport;

/// <summary>Directory junctions for tests (<c>cmd /c mklink /J</c>; needs no administrator rights).</summary>
internal static class TestJunction
{
    public static void Create(string link, string target)
    {
        var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), $"/c mklink /J \"{link}\" \"{target}\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        using var process = Process.Start(info)!;
        var output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0 && Directory.Exists(link), "mklink /J failed: " + output);
        Assert.True((File.GetAttributes(link) & FileAttributes.ReparsePoint) != 0, "Not a junction: " + link);
    }
}

/// <summary>A deny ACE for the current user on a folder, removed on dispose.</summary>
[SupportedOSPlatform("windows")]
internal sealed class DenyAccess : IDisposable
{
    private readonly DirectoryInfo _directory;
    private readonly FileSystemAccessRule _rule;

    public DenyAccess(string directory, FileSystemRights rights)
    {
        _directory = new DirectoryInfo(directory);
        _rule = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, rights, InheritanceFlags.None, PropagationFlags.None, AccessControlType.Deny);
        var security = _directory.GetAccessControl();
        security.AddAccessRule(_rule);
        _directory.SetAccessControl(security);
    }

    public void Dispose()
    {
        var security = _directory.GetAccessControl();
        security.RemoveAccessRule(_rule);
        _directory.SetAccessControl(security);
    }
}
