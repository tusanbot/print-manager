namespace PrintManager.Documents.Images;

/// <summary>Immutable metadata for an imported JPEG or PNG image.</summary>
public sealed record ImageDocument(
    Guid Id,
    string FileName,
    string SourcePath,
    long SizeBytes,
    string Sha256,
    int WidthPixels,
    int HeightPixels,
    int ImportOrder,
    DateTimeOffset ImportedAtUtc);
