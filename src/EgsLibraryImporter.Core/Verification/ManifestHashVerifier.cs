using System.Security;
using System.Security.Cryptography;
using EgsLibraryImporter.Core.Manifests;
using EgsLibraryImporter.Core.Scanning;

namespace EgsLibraryImporter.Core.Verification;

public sealed record HashVerificationProgress(
    int FilesProcessed,
    int FilesTotal,
    long BytesProcessed,
    long BytesTotal,
    string CurrentFile);

public sealed record HashMismatch(string RelativePath, string ExpectedSha1, string ActualSha1);

public sealed record HashVerificationResult
{
    public required int TotalFiles { get; init; }

    public required long TotalBytes { get; init; }

    public required IReadOnlyList<string> Missing { get; init; }

    public required IReadOnlyList<FileSizeMismatch> SizeMismatches { get; init; }

    public required IReadOnlyList<HashMismatch> HashMismatches { get; init; }

    /// <summary>Files that exist but could not be read.</summary>
    public required IReadOnlyList<PathIssue> Unreadable { get; init; }

    public bool IsValid => Missing.Count == 0 && SizeMismatches.Count == 0 && HashMismatches.Count == 0 && Unreadable.Count == 0;
}

/// <summary>Full SHA-1 check of the files of a build manifest. Sequential, streaming, cancellable.</summary>
public static class ManifestHashVerifier
{
    private const int BufferSize = 1024 * 1024;
    private const long ProgressStep = 16L * 1024 * 1024;

    public static async Task<HashVerificationResult> VerifyAsync(
        string gameDirectory,
        BuildManifest manifest,
        IProgress<HashVerificationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gameDirectory);
        ArgumentNullException.ThrowIfNull(manifest);

        var root = GameFilePaths.RootWithSeparator(gameDirectory);
        var missing = new List<string>();
        var sizes = new List<FileSizeMismatch>();
        var hashes = new List<HashMismatch>();
        var unreadable = new List<PathIssue>();
        var total = manifest.Files.Count;
        var totalBytes = manifest.BuildSize;
        long processed = 0;
        var buffer = new byte[BufferSize];

        for (var i = 0; i < total; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var file = manifest.Files[i];
            progress?.Report(new HashVerificationProgress(i, total, processed, totalBytes, file.RelativePath));

            var fullPath = GameFilePaths.ResolveInside(root, file.RelativePath);
            FileInfo? info = null;
            if (fullPath is not null)
            {
                try
                {
                    info = new FileInfo(fullPath);
                    if (!info.Exists)
                    {
                        info = null;
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
                {
                    info = null;
                }
            }

            if (info is null)
            {
                missing.Add(file.RelativePath);
                processed += file.Size;
                continue;
            }

            if (info.Length != file.Size)
            {
                sizes.Add(new FileSizeMismatch(file.RelativePath, file.Size, info.Length));
                processed += file.Size;
                continue;
            }

            var fileStart = processed;
            try
            {
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
                var stream = new FileStream(fullPath!, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.Asynchronous | FileOptions.SequentialScan);
                await using (stream.ConfigureAwait(false))
                {
                    long sinceReport = 0;
                    int read;
                    while ((read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                    {
                        hash.AppendData(buffer, 0, read);
                        processed += read;
                        sinceReport += read;
                        if (sinceReport >= ProgressStep)
                        {
                            sinceReport = 0;
                            progress?.Report(new HashVerificationProgress(i, total, processed, totalBytes, file.RelativePath));
                        }
                    }
                }

                var actual = Convert.ToHexStringLower(hash.GetHashAndReset());
                if (!string.Equals(actual, file.Sha1, StringComparison.OrdinalIgnoreCase))
                {
                    hashes.Add(new HashMismatch(file.RelativePath, file.Sha1, actual));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
            {
                unreadable.Add(new PathIssue(file.RelativePath, ex.Message));
            }

            processed = fileStart + file.Size;
        }

        progress?.Report(new HashVerificationProgress(total, total, processed, totalBytes, string.Empty));
        return new HashVerificationResult
        {
            TotalFiles = total,
            TotalBytes = totalBytes,
            Missing = missing,
            SizeMismatches = sizes,
            HashMismatches = hashes,
            Unreadable = unreadable,
        };
    }
}
