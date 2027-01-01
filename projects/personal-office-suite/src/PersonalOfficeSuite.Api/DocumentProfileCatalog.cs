using System.Text;
using System.Text.RegularExpressions;

namespace PersonalOfficeSuite.Api;

/// <summary>
/// Whitelists inert interchange formats accepted by the first document storage API.
/// This is an archive/storage profile, not a claim that the API has opened or validated
/// every semantic part of a document.
/// </summary>
public sealed record DocumentProfile(
    string EngineId,
    string Extension,
    string ContentType,
    string ResourceType,
    DocumentSignatureKind SignatureKind);

public enum DocumentSignatureKind
{
    ZipLocalFile,
    SqliteDatabase,
    Rfc822Message
}

public static class DocumentProfileCatalog
{
    private static readonly IReadOnlyDictionary<string, DocumentProfile> Profiles =
        new Dictionary<string, DocumentProfile>(StringComparer.OrdinalIgnoreCase)
        {
            ["word"] = new(
                "word",
                ".docx",
                "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                "word-document",
                DocumentSignatureKind.ZipLocalFile),
            ["excel"] = new(
                "excel",
                ".xlsx",
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                "excel-workbook",
                DocumentSignatureKind.ZipLocalFile),
            ["powerpoint"] = new(
                "powerpoint",
                ".pptx",
                "application/vnd.openxmlformats-officedocument.presentationml.presentation",
                "powerpoint-presentation",
                DocumentSignatureKind.ZipLocalFile),
            ["outlook"] = new(
                "outlook",
                ".eml",
                "message/rfc822",
                "outlook-message",
                DocumentSignatureKind.Rfc822Message),
            ["onenote"] = new(
                "onenote",
                ".posnote",
                "application/vnd.personalofficesuite.notebook+zip",
                "onenote-notebook",
                DocumentSignatureKind.ZipLocalFile),
            ["access"] = new(
                "access",
                ".posdb",
                "application/vnd.personalofficesuite.database",
                "access-database",
                DocumentSignatureKind.SqliteDatabase)
        };

    public static bool TryResolve(
        string? engineId,
        string? fileName,
        string? contentType,
        out DocumentProfile profile)
    {
        profile = null!;

        if (string.IsNullOrWhiteSpace(engineId)
            || string.IsNullOrWhiteSpace(fileName)
            || string.IsNullOrWhiteSpace(contentType)
            || !Profiles.TryGetValue(engineId.Trim(), out var candidate))
        {
            return false;
        }

        if (!string.Equals(
                Path.GetExtension(fileName),
                candidate.Extension,
                StringComparison.OrdinalIgnoreCase)
            || !string.Equals(contentType.Trim(), candidate.ContentType, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        profile = candidate;
        return true;
    }

    public static bool ValidateSignature(DocumentProfile profile, ReadOnlySpan<byte> prefix)
    {
        return profile.SignatureKind switch
        {
            DocumentSignatureKind.ZipLocalFile =>
                prefix.Length >= 4
                && prefix[0] == 0x50
                && prefix[1] == 0x4B
                && prefix[2] == 0x03
                && prefix[3] == 0x04,

            DocumentSignatureKind.SqliteDatabase =>
                prefix.Length >= 16
                && prefix[..16].SequenceEqual("SQLite format 3\0"u8),

            DocumentSignatureKind.Rfc822Message =>
                HasRfc822Header(prefix),

            _ => false
        };
    }

    public static int RequiredPrefixBytes(DocumentProfile profile) =>
        profile.SignatureKind switch
        {
            DocumentSignatureKind.ZipLocalFile => 4,
            DocumentSignatureKind.SqliteDatabase => 16,
            DocumentSignatureKind.Rfc822Message => 512,
            _ => 512
        };

    private static bool HasRfc822Header(ReadOnlySpan<byte> prefix)
    {
        if (prefix.IsEmpty)
        {
            return false;
        }

        var text = Encoding.ASCII.GetString(prefix);
        var firstLine = text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None)[0];
        return firstLine.Length is >= 3 and <= 78
            && Regex.IsMatch(
                firstLine,
                "^[A-Za-z0-9][A-Za-z0-9-]*:[\\t ]*[^\\r\\n]*$",
                RegexOptions.CultureInvariant);
    }
}
