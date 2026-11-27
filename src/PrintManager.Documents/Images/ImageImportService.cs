namespace PrintManager.Documents.Images;

/// <summary>Imports multiple image files in their supplied order.</summary>
public sealed class ImageImportService(ImageDocumentInspector? inspector = null)
{
    private readonly ImageDocumentInspector _inspector = inspector ?? new ImageDocumentInspector();

    public async Task<IReadOnlyList<ImageDocument>> ImportAsync(
        IEnumerable<string> paths,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var sourcePaths = paths.Select(path =>
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(path);
            return Path.GetFullPath(path);
        }).ToArray();

        if (sourcePaths.Length == 0)
            throw new ArgumentException("Select at least one image.", nameof(paths));
        if (sourcePaths.Distinct(StringComparer.OrdinalIgnoreCase).Count() != sourcePaths.Length)
            throw new ArgumentException("The same image cannot be imported more than once in a batch.", nameof(paths));

        var documents = new List<ImageDocument>(sourcePaths.Length);
        for (var index = 0; index < sourcePaths.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            documents.Add(await _inspector.InspectAsync(sourcePaths[index], index, cancellationToken));
        }

        return documents;
    }

    /// <summary>Returns the requested order and rewrites ImportOrder without changing source files.</summary>
    public static IReadOnlyList<ImageDocument> Reorder(
        IEnumerable<ImageDocument> documents,
        IEnumerable<Guid> orderedIds)
    {
        ArgumentNullException.ThrowIfNull(documents);
        ArgumentNullException.ThrowIfNull(orderedIds);

        var items = documents.ToArray();
        var ids = orderedIds.ToArray();
        if (ids.Length != items.Length ||
            ids.Distinct().Count() != ids.Length ||
            items.Select(item => item.Id).Distinct().Count() != items.Length)
        {
            throw new ArgumentException("The order must contain every imported image ID exactly once.", nameof(orderedIds));
        }

        var byId = items.ToDictionary(item => item.Id);
        if (ids.Any(id => !byId.ContainsKey(id)))
            throw new ArgumentException("The order contains an unknown image ID.", nameof(orderedIds));

        return ids.Select((id, index) => byId[id] with { ImportOrder = index }).ToArray();
    }
}
