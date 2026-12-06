using System.Text;
using EgsLibraryImporter.Core.Importing;

namespace EgsLibraryImporter.Cli;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

        if (!OperatingSystem.IsWindows())
        {
            Console.Error.WriteLine("error: this tool runs on Windows only.");
            return ExitCodes.Usage;
        }

        using var cancellation = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cancellation.Cancel();
        };

        var environment = new CliEnvironment(ImportServices.CreateDefault());
        return await CliApp.RunAsync(args, Console.Out, Console.Error, environment, cancellation.Token).ConfigureAwait(false);
    }
}

internal static class ExitCodes
{
    public const int Success = 0;
    public const int Usage = 1;
    public const int Io = 2;
    public const int Cancelled = 3;
    public const int Refused = 4;
    public const int Failed = 5;
    public const int VerifyProblems = 6;
}

/// <summary>Operating system services used by the CLI; tests pass fakes.</summary>
internal sealed record CliEnvironment(ImportServices Services);
