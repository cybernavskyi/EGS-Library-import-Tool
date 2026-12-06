namespace EgsLibraryImporter.Core.Manifests;

public enum ManifestErrorKind
{
    /// <summary>The file is not a build manifest at all.</summary>
    NotAManifest,

    /// <summary>Legacy JSON manifest; only the binary format is supported.</summary>
    JsonManifestUnsupported,

    /// <summary>Encrypted manifest; not supported.</summary>
    EncryptedUnsupported,

    /// <summary>SHA-1 of the decompressed data does not match the header.</summary>
    HashMismatch,

    /// <summary>Declared sizes exceed the reader limits.</summary>
    TooLarge,

    /// <summary>Truncated or structurally invalid data.</summary>
    Corrupt,

    /// <summary>
    /// A file name of the manifest is not a safe relative Windows path (device name, colon, a component ending with
    /// a dot or space, "..", absolute path, ...).
    /// </summary>
    UnsafeFilePath,

    /// <summary>The manifest file name is not a 32-character hexadecimal installation id; it is ignored.</summary>
    InvalidFileName,
}

public sealed class ManifestFormatException : Exception
{
    public ManifestFormatException(ManifestErrorKind kind, string message)
        : base(message)
    {
        Kind = kind;
    }

    public ManifestFormatException(ManifestErrorKind kind, string message, Exception innerException)
        : base(message, innerException)
    {
        Kind = kind;
    }

    public ManifestErrorKind Kind { get; }
}
