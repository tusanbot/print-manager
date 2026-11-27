namespace PrintManager.Documents.Models;

/// <summary>
/// Immutable description of an imported source file. The source path is retained for
/// read-only processing; document operations must be represented separately.
/// </summary>
public sealed record ImportedDocument(
    Guid Id,
    string FileName,
    string SourcePath,
    long SizeBytes,
    string Sha256,
    int PageCount,
    DateTimeOffset ImportedAtUtc);
