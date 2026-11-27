using PrintManager.Documents.Images;
namespace PrintManager.Desktop.ViewModels;
public sealed class ImageItemViewModel(ImageDocument document)
{
 public ImageDocument Document { get; } = document;
 public string FileName => Document.FileName;
 public string Dimensions => $"{Document.WidthPixels} × {Document.HeightPixels}";
 public string Size => Document.SizeBytes < 1024 * 1024 ? $"{Document.SizeBytes / 1024d:0.0} KB" : $"{Document.SizeBytes / (1024d * 1024d):0.00} MB";
 public int Order => Document.ImportOrder + 1;
}