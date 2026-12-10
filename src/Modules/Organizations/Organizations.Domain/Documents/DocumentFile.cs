using System.Diagnostics.CodeAnalysis;
using Organizations.Domain.Common;

namespace Organizations.Domain.Documents;

/// <summary>Validated description of a document's file (what the client says it will upload).</summary>
public sealed record DocumentFile
{
    public const int FileNameMaxLength = 255;
    public const int ContentTypeMaxLength = 100;
    public const long MaxFileSizeBytes = 20 * 1024 * 1024;

    /// <summary>Accepted content types: scans and photos of documents.</summary>
    public static readonly IReadOnlySet<string> AllowedContentTypes = new HashSet<string>(StringComparer.Ordinal)
    {
        "application/pdf",
        "image/jpeg",
        "image/png",
    };

    private DocumentFile(string originalFileName, string contentType, long fileSize)
    {
        OriginalFileName = originalFileName;
        ContentType = contentType;
        FileSize = fileSize;
    }

    /// <summary>File name only (no path), as supplied by the client. Never used to build a storage path.</summary>
    public string OriginalFileName { get; }

    public string ContentType { get; }

    public long FileSize { get; }

    public static bool TryCreate(string? originalFileName, string? contentType, long fileSize, [NotNullWhen(true)] out DocumentFile? file, [NotNullWhen(false)] out ValidationFailure? failure)
    {
        file = null;
        var name = originalFileName?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > FileNameMaxLength || name is "." or ".."
            || name.Any(c => char.IsControl(c) || c is '/' or '\\' or ':' or '*' or '?' or '"' or '<' or '>' or '|'))
        {
            failure = new("Document.FileNameInvalid", $"The file name is required, at most {FileNameMaxLength} characters, and must not contain a path or reserved characters.");
            return false;
        }

        var type = contentType?.Trim().ToLowerInvariant();
        if (type is null || !AllowedContentTypes.Contains(type))
        {
            failure = new("Document.ContentTypeNotAllowed", "Only PDF, JPEG and PNG documents are accepted.");
            return false;
        }

        if (fileSize is <= 0 or > MaxFileSizeBytes)
        {
            failure = new("Document.FileSizeInvalid", $"The file size must be between 1 byte and {MaxFileSizeBytes / (1024 * 1024)} MB.");
            return false;
        }

        file = new DocumentFile(name, type, fileSize);
        failure = null;
        return true;
    }
}
