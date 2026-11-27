using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Media.Imaging;
using PrintManager.Desktop.Commands;
using PrintManager.Documents.Images;
namespace PrintManager.Desktop.ViewModels;
public sealed class MainViewModel : INotifyPropertyChanged
{
 private readonly ImageImportService _importService = new();
 private readonly ImagePdfConverter _pdfConverter = new();
 private ImageItemViewModel? _selectedImage;
 private BitmapImage? _previewImage;
 private string _status = "برای شروع، تصاویر خود را وارد کنید.";
 private bool _numberingEnabled;
 private int _startNumber = 1, _increment = 1, _minimumDigits = 1;
 private string _prefix = "", _suffix = "", _textColor = "#000000", _backgroundColor = "";
 private ImageNumberPlacement _placement = ImageNumberPlacement.BottomRight;
 private double _fontSize = 18, _margin = 18;
 public MainViewModel()
 {
  MoveUpCommand = new RelayCommand(() => MoveSelected(-1), () => SelectedImage is not null && Images.IndexOf(SelectedImage) > 0);
  MoveDownCommand = new RelayCommand(() => MoveSelected(1), () => SelectedImage is not null && Images.IndexOf(SelectedImage) >= 0 && Images.IndexOf(SelectedImage) < Images.Count - 1);
  RemoveCommand = new RelayCommand(RemoveSelected, () => SelectedImage is not null);
 }
 public ObservableCollection<ImageItemViewModel> Images { get; } = [];
 public IReadOnlyList<ImageNumberPlacement> Placements { get; } = Enum.GetValues<ImageNumberPlacement>();
 public RelayCommand MoveUpCommand { get; }
 public RelayCommand MoveDownCommand { get; }
 public RelayCommand RemoveCommand { get; }
 public ImageItemViewModel? SelectedImage { get => _selectedImage; set { if (SetProperty(ref _selectedImage, value)) { LoadPreview(); RefreshCommands(); } } }
 public BitmapImage? PreviewImage { get => _previewImage; private set => SetProperty(ref _previewImage, value); }
 public string Status { get => _status; private set => SetProperty(ref _status, value); }
 public bool NumberingEnabled { get => _numberingEnabled; set => SetProperty(ref _numberingEnabled, value); }
 public int StartNumber { get => _startNumber; set => SetProperty(ref _startNumber, value); }
 public int Increment { get => _increment; set => SetProperty(ref _increment, value); }
 public int MinimumDigits { get => _minimumDigits; set => SetProperty(ref _minimumDigits, value); }
 public string Prefix { get => _prefix; set => SetProperty(ref _prefix, value); }
 public string Suffix { get => _suffix; set => SetProperty(ref _suffix, value); }
 public ImageNumberPlacement Placement { get => _placement; set => SetProperty(ref _placement, value); }
 public double FontSize { get => _fontSize; set => SetProperty(ref _fontSize, value); }
 public double Margin { get => _margin; set => SetProperty(ref _margin, value); }
 public string TextColor { get => _textColor; set => SetProperty(ref _textColor, value); }
 public string BackgroundColor { get => _backgroundColor; set => SetProperty(ref _backgroundColor, value); }
 public async Task ImportImagesAsync(IEnumerable<string> paths)
 {
  var imported = await _importService.ImportAsync(paths);
  var combined = Images.Select(x => x.Document).Concat(imported).Select((x, i) => x with { ImportOrder = i }).ToArray();
  Images.Clear();
  foreach (var item in combined) Images.Add(new ImageItemViewModel(item));
  SelectedImage = Images.FirstOrDefault();
  Status = $"{imported.Count} تصویر وارد شد. مجموع تصاویر: {Images.Count}.";
  RefreshCommands();
 }
 public void ExportPdf(string outputPath)
 {
  _pdfConverter.ConvertToPdf(Images.Select(x => x.Document), outputPath, new ImagePdfOptions
  {
   Numbering = new ImageNumberingOptions
   {
    Enabled = NumberingEnabled, StartNumber = StartNumber, Increment = Increment,
    MinimumDigits = MinimumDigits, Prefix = Prefix, Suffix = Suffix, Placement = Placement,
    FontSizePoints = FontSize, MarginPoints = Margin, TextColor = TextColor,
    BackgroundColor = string.IsNullOrWhiteSpace(BackgroundColor) ? null : BackgroundColor
   }
  });
  Status = $"فایل PDF با {Images.Count} صفحه ساخته شد: {Path.GetFileName(outputPath)}";
 }
 private void LoadPreview()
 {
  if (SelectedImage is null) { PreviewImage = null; return; }
  var bitmap = new BitmapImage();
  bitmap.BeginInit(); bitmap.CacheOption = BitmapCacheOption.OnLoad;
  bitmap.UriSource = new Uri(SelectedImage.Document.SourcePath, UriKind.Absolute);
  bitmap.DecodePixelWidth = 1200; bitmap.EndInit(); bitmap.Freeze();
  PreviewImage = bitmap;
 }
 private void MoveSelected(int offset)
 {
  if (SelectedImage is null) return;
  var id = SelectedImage.Document.Id;
  var oldIndex = Images.IndexOf(SelectedImage); var newIndex = oldIndex + offset;
  if (newIndex < 0 || newIndex >= Images.Count) return;
  Images.Move(oldIndex, newIndex); NormalizeOrder(id);
 }
 private void RemoveSelected()
 {
  if (SelectedImage is null) return;
  var index = Images.IndexOf(SelectedImage); Images.RemoveAt(index); NormalizeOrder(null);
  SelectedImage = Images.Count == 0 ? null : Images[Math.Min(index, Images.Count - 1)];
  Status = "تصویر از فهرست حذف شد؛ فایل اصلی دست‌نخورده باقی ماند.";
 }
 private void NormalizeOrder(Guid? selectedId)
 {
  var normalized = Images.Select((x, i) => new ImageItemViewModel(x.Document with { ImportOrder = i })).ToArray();
  Images.Clear(); foreach (var item in normalized) Images.Add(item);
  SelectedImage = selectedId.HasValue ? Images.FirstOrDefault(x => x.Document.Id == selectedId.Value) : null;
  RefreshCommands();
 }
 private void RefreshCommands() { MoveUpCommand.RaiseCanExecuteChanged(); MoveDownCommand.RaiseCanExecuteChanged(); RemoveCommand.RaiseCanExecuteChanged(); }
 public event PropertyChangedEventHandler? PropertyChanged;
 private bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? name = null)
 {
  if (EqualityComparer<T>.Default.Equals(field, value)) return false;
  field = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name)); return true;
 }
}