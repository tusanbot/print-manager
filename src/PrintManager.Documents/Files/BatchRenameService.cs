using System.Text;
using System.Text.RegularExpressions;

namespace PrintManager.Documents.Files;

public sealed record BatchRenameOptions
{
    public string Pattern { get; init; } = "{name}";
    public string Prefix { get; init; } = "";
    public string Suffix { get; init; } = "";
    public int StartNumber { get; init; } = 1;
    public int NumberDigits { get; init; } = 2;
    public bool PreserveExtension { get; init; } = true;
}

public sealed record RenamePreview(string SourcePath, string TargetPath);

public sealed class BatchRenameService
{
    public IReadOnlyList<RenamePreview> Preview(IEnumerable<string> paths, BatchRenameOptions options)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(options);
        if (options.StartNumber < 0 || options.NumberDigits is < 1 or > 10)
            throw new ArgumentOutOfRangeException(nameof(options), "Start number and digit count are invalid.");
        var sources = paths.Select(Path.GetFullPath).ToArray();
        if (sources.Length == 0) throw new ArgumentException("Select at least one file.", nameof(paths));
        if (sources.Distinct(StringComparer.OrdinalIgnoreCase).Count() != sources.Length)
            throw new ArgumentException("A file may appear only once.", nameof(paths));
        if (sources.Any(path => !File.Exists(path)))
            throw new FileNotFoundException("One or more selected files no longer exist.");
        var directory = Path.GetDirectoryName(sources[0])!;
        if (sources.Any(path => !string.Equals(Path.GetDirectoryName(path), directory, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("Batch rename requires files from the same folder.", nameof(paths));

        var result = new List<RenamePreview>(sources.Length);
        for (var index = 0; index < sources.Length; index++)
        {
            var source = sources[index];
            var name = Path.GetFileNameWithoutExtension(source);
            var extension = options.PreserveExtension ? Path.GetExtension(source) : "";
            var numbered = checked(options.StartNumber + index).ToString($"D{options.NumberDigits}", System.Globalization.CultureInfo.InvariantCulture);
            var stem = options.Pattern
                .Replace("{name}", name, StringComparison.Ordinal)
                .Replace("{number}", numbered, StringComparison.Ordinal)
                .Replace("{index}", (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
            stem = Sanitize(options.Prefix + stem + options.Suffix);
            if (string.IsNullOrWhiteSpace(stem)) throw new ArgumentException("The generated file name cannot be empty.", nameof(options));
            result.Add(new RenamePreview(source, Path.Combine(directory, stem + extension)));
        }

        var targets = result.Select(item => item.TargetPath).ToArray();
        if (targets.Distinct(StringComparer.OrdinalIgnoreCase).Count() != targets.Length)
            throw new IOException("The rename pattern generates duplicate target names.");
        var sourceSet = sources.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var conflict = targets.FirstOrDefault(target => File.Exists(target) && !sourceSet.Contains(target));
        if (conflict is not null) throw new IOException($"A target file already exists: {Path.GetFileName(conflict)}");
        return result;
    }

    public IReadOnlyList<RenamePreview> Rename(IEnumerable<string> paths, BatchRenameOptions options)
    {
        var preview = Preview(paths, options);
        var temporary = new List<(string Temp, string Target)>();
        try
        {
            foreach (var item in preview)
            {
                var temp = item.SourcePath + ".pm-rename-" + Guid.NewGuid().ToString("N");
                File.Move(item.SourcePath, temp);
                temporary.Add((temp, item.TargetPath));
            }
            foreach (var item in temporary) File.Move(item.Temp, item.Target);
            return preview;
        }
        catch
        {
            foreach (var item in temporary.AsEnumerable().Reverse())
            {
                var original = preview.First(p => string.Equals(p.TargetPath, item.Target, StringComparison.OrdinalIgnoreCase)).SourcePath;
                var recoveryPath = File.Exists(item.Temp) ? item.Temp : item.Target;
                if (File.Exists(recoveryPath) && !File.Exists(original)) File.Move(recoveryPath, original);
            }
            throw;
        }
    }

    private static string Sanitize(string value)
    {
        var invalid = Regex.Escape(new string(Path.GetInvalidFileNameChars()));
        return Regex.Replace(value, $"[{invalid}]", "_").Trim().TrimEnd('.');
    }
}
