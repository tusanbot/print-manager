using PrintManager.Core.Printing;
using Xunit;

namespace PrintManager.Core.Tests;

public sealed class PrintPresetStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "print-manager-presets-" + Guid.NewGuid().ToString("N"));
    private string PathName => Path.Combine(_directory, "presets.json");

    [Fact]
    public void SavesAndReloadsNamedPresetsWithoutDuplicatingNames()
    {
        var store = new PrintPresetStore(PathName);
        store.Save(new PrintPreset("جزوه", new PrintLayoutOptions { PagesPerSheet = PagesPerSheet.Two }, true));
        store.Save(new PrintPreset("جزوه", new PrintLayoutOptions { PagesPerSheet = PagesPerSheet.Four }, false));
        var loaded = store.Load();
        var preset = Assert.Single(loaded);
        Assert.Equal("جزوه", preset.Name);
        Assert.Equal(PagesPerSheet.Four, preset.Layout.PagesPerSheet);
        Assert.False(preset.Duplex);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
    }
}
