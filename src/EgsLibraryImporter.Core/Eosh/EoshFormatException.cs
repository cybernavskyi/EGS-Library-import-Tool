namespace EgsLibraryImporter.Core.Eosh;

public enum EoshErrorKind
{
    /// <summary>The file could not be read from disk.</summary>
    IoError,

    /// <summary>The file is not valid JSON.</summary>
    InvalidJson,

    /// <summary>The entry root is not the supported <c>v4</c> version.</summary>
    UnsupportedVersion,

    /// <summary>Valid JSON, but required fields are missing or have the wrong type.</summary>
    InvalidStructure,

    /// <summary>The file is larger than any real file of this kind; it is not read.</summary>
    TooLarge,
}

/// <summary>
/// Error reading an EOSH file. Messages never contain field values from the file
/// (in particular never <c>manifestUris</c>), only field names and positions.
/// </summary>
public sealed class EoshFormatException : Exception
{
    public EoshFormatException(EoshErrorKind kind, string message)
        : base(message)
    {
        Kind = kind;
    }

    public EoshErrorKind Kind { get; }
}
