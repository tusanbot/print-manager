namespace PrintManager.Core.Printing;

public sealed record PrintPreset(string Name, PrintLayoutOptions Layout, bool Duplex = false, string? Description = null);

public sealed class PrintPresetStore
{
    private readonly string _path;
    public PrintPresetStore(string? path = null)
    {
        _path = path ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PrintManager", "presets.json");
    }

    public IReadOnlyList<PrintPreset> Load()
    {
        if (!File.Exists(_path)) return Array.Empty<PrintPreset>();
        var json = File.ReadAllText(_path);
        return System.Text.Json.JsonSerializer.Deserialize<List<PrintPreset>>(json) ?? [];
    }

    public void Save(PrintPreset preset)
    {
        ArgumentNullException.ThrowIfNull(preset);
        if (string.IsNullOrWhiteSpace(preset.Name)) throw new ArgumentException("Preset name is required.", nameof(preset));
        preset.Layout.Validate();
        var presets = Load().Where(item => !string.Equals(item.Name,preset.Name,StringComparison.OrdinalIgnoreCase)).Append(preset).ToArray();
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temp=_path+"."+Guid.NewGuid().ToString("N")+".tmp";
        File.WriteAllText(temp,System.Text.Json.JsonSerializer.Serialize(presets,new System.Text.Json.JsonSerializerOptions{WriteIndented=true}));
        File.Move(temp,_path,true);
    }
}
