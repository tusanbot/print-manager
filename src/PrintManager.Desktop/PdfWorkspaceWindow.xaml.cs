using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using DragEventArgs = System.Windows.DragEventArgs;
using Point = System.Windows.Point;
using DragDropEffects = System.Windows.DragDropEffects;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;
using SaveFileDialog = Microsoft.Win32.SaveFileDialog;
using MessageBox = System.Windows.MessageBox;
using System.Windows.Media.Imaging;
using System.IO;
using PdfiumViewer.Core;
using PdfPigDocument = UglyToad.PdfPig.PdfDocument;
using Microsoft.Win32;
using PrintManager.Documents.Models;
using PrintManager.Documents.Pdf;
using PrintManager.Core.PageSelection;

namespace PrintManager.Desktop;

public partial class PdfWorkspaceWindow : Window
{
    private readonly PdfDocumentInspector _inspector = new();
    private readonly PdfDocumentEditor _editor = new();
    private readonly WorkspaceViewModel _vm = new();

    public PdfWorkspaceWindow()
    {
        InitializeComponent();
        DataContext = _vm;
    }

    private Point _dragStart;
    private PageItem? _draggedPage;

    private void PagesGrid_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (PagesGrid.SelectedItem is not PageItem page || _vm.SelectedDocument is null)
        {
            _vm.PreviewImage = null;
            return;
        }

        try
        {
            using var pdf = PdfDocument.Load(_vm.SelectedDocument.Document.SourcePath);
            var size = pdf.PageSizes[page.SourcePageNumber - 1];
            const int maxWidth = 260;
            const int maxHeight = 340;
            var scale = Math.Min((double)maxWidth / size.Width, (double)maxHeight / size.Height);
            var width = Math.Max(1, (int)Math.Round(size.Width * scale));
            var height = Math.Max(1, (int)Math.Round(size.Height * scale));
            using var rendered = pdf.Render(page.SourcePageNumber - 1, width, height, 96f, 96f, false);
            using var stream = new MemoryStream();
            rendered.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
            stream.Position = 0;
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.StreamSource = stream;
            bitmap.EndInit();
            bitmap.Freeze();
            _vm.PreviewImage = bitmap;
            _vm.Status = $"پیش‌نمایش صفحه {page.SourcePageNumber} بارگذاری شد.";
        }
        catch (Exception ex)
        {
            _vm.PreviewImage = null;
            _vm.Status = $"پیش‌نمایش این صفحه در دسترس نیست: {ex.Message}";
        }
    }

    private void PagesGrid_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragStart = e.GetPosition(PagesGrid);
        _draggedPage = (e.OriginalSource as FrameworkElement)?.DataContext as PageItem;
    }

    private void PagesGrid_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _draggedPage is null) return;
        var position = e.GetPosition(PagesGrid);
        if (Math.Abs(position.X - _dragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(position.Y - _dragStart.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        DragDrop.DoDragDrop(PagesGrid, _draggedPage, DragDropEffects.Move);
        _draggedPage = null;
    }

    private void PagesGrid_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(typeof(PageItem)) ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }

    private void PagesGrid_Drop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(typeof(PageItem)) || e.Data.GetData(typeof(PageItem)) is not PageItem dragged) return;
        var target = (e.OriginalSource as FrameworkElement)?.DataContext as PageItem;
        if (target is null || ReferenceEquals(target, dragged)) return;
        var from = _vm.Pages.IndexOf(dragged);
        var to = _vm.Pages.IndexOf(target);
        if (from < 0 || to < 0) return;
        _vm.Pages.Move(from, to);
        _vm.NormalizePageNumbers();
        PagesGrid.SelectedItem = dragged;
        _vm.Status = "صفحه جابه‌جا شد؛ برای ثبت در فایل، «ذخیره ترتیب جدید» را بزنید.";
    }

    private async void ImportPdf_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "انتخاب فایل‌های PDF", Filter = "PDF|*.pdf", Multiselect = true, CheckFileExists = true };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            IsEnabled = false;
            foreach (var path in dialog.FileNames)
            {
                var doc = await _inspector.InspectAsync(path);
                _vm.AddDocument(doc);
            }
            _vm.Status = $"{dialog.FileNames.Length} فایل بررسی شد.";
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "خطا در ورود PDF", MessageBoxButton.OK, MessageBoxImage.Error); }
        finally { IsEnabled = true; }
    }

    private void ApplySelection_Click(object sender, RoutedEventArgs e)
    {
        if (_vm.SelectedDocument is null) return;
        try
        {
            var ranges = new List<PageRange>();
            var rawRanges = RangesInput.Text.Trim();
            if (!string.IsNullOrWhiteSpace(rawRanges))
            {
                foreach (var token in rawRanges.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                {
                    var parts = token.Split('-', StringSplitOptions.TrimEntries);
                    if (parts.Length is < 1 or > 2 ||
                        !int.TryParse(parts[0], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var start))
                        throw new FormatException($"محدوده نامعتبر است: {token}");
                    var end = start;
                    if (parts.Length == 2 &&
                        !int.TryParse(parts[1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out end))
                        throw new FormatException($"محدوده نامعتبر است: {token}");
                    ranges.Add(new PageRange(start, end));
                }
            }

            var parity = ParityPicker.SelectedIndex switch
            {
                1 => PageParity.Odd,
                2 => PageParity.Even,
                _ => PageParity.All
            };
            var selected = PageSelectionEngine.Select(_vm.Pages.Count, new PageSelectionRequest
            {
                Ranges = ranges.Count == 0 ? null : ranges,
                Parity = parity,
                Reverse = ReversePicker.IsChecked == true
            }).ToHashSet();

            foreach (var page in _vm.Pages)
                page.IsSelected = selected.Contains(page.SourcePageNumber);

            _vm.Status = $"فیلتر اعمال شد؛ {selected.Count} صفحه انتخاب شد.";
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "فیلتر صفحات نامعتبر است", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void SelectAll_Click(object sender, RoutedEventArgs e) { foreach (var page in _vm.Pages) page.IsSelected = true; }
    private void ClearSelection_Click(object sender, RoutedEventArgs e) { foreach (var page in _vm.Pages) page.IsSelected = false; }

    private void MoveUp_Click(object sender, RoutedEventArgs e) => MovePage(-1);
    private void MoveDown_Click(object sender, RoutedEventArgs e) => MovePage(1);

    private void MovePage(int offset)
    {
        if (PagesGrid.SelectedItem is not PageItem page) return;
        var from = _vm.Pages.IndexOf(page);
        var to = from + offset;
        if (to < 0 || to >= _vm.Pages.Count) return;
        _vm.Pages.Move(from, to);
        _vm.NormalizePageNumbers();
        PagesGrid.SelectedItem = page;
        _vm.Status = "ترتیب صفحات برای خروجی تغییر کرد.";
    }

    private void Extract_Click(object sender, RoutedEventArgs e)
    {
        var selected = _vm.Pages.Where(p => p.IsSelected).Select(p => p.SourcePageNumber).ToArray();
        if (_vm.SelectedDocument is null || selected.Length == 0) { MessageBox.Show(this, "یک سند و حداقل یک صفحه را انتخاب کنید."); return; }
        var path = AskOutputPath("pages-extracted.pdf");
        if (path is null) return;
        try
        {
            _editor.ExtractPages(_vm.SelectedDocument.Document.SourcePath, selected, path);
            _vm.Status = $"{selected.Length} صفحه در فایل جدید استخراج شد: {System.IO.Path.GetFileName(path)}";
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "خطا در استخراج", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        var selected = _vm.Pages.Where(p => p.IsSelected).Select(p => p.SourcePageNumber).ToArray();
        if (_vm.SelectedDocument is null || selected.Length == 0) { MessageBox.Show(this, "صفحات موردنظر را انتخاب کنید."); return; }
        if (selected.Length >= _vm.Pages.Count) { MessageBox.Show(this, "نمی‌توان همه صفحات را حذف کرد؛ سند خروجی باید حداقل یک صفحه داشته باشد."); return; }
        var path = AskOutputPath("pages-removed.pdf");
        if (path is null) return;
        try
        {
            _editor.RemovePages(_vm.SelectedDocument.Document.SourcePath, selected, path);
            _vm.Status = $"{selected.Length} صفحه حذف شد؛ نسخه جدید ساخته شد: {System.IO.Path.GetFileName(path)}";
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "خطا در حذف صفحات", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private void Reorder_Click(object sender, RoutedEventArgs e)
    {
        if (_vm.SelectedDocument is null) return;
        var path = AskOutputPath("pages-reordered.pdf");
        if (path is null) return;
        try
        {
            _editor.ReorderPages(_vm.SelectedDocument.Document.SourcePath, _vm.Pages.Select(p => p.SourcePageNumber), path);
            _vm.Status = $"نسخه مرتب‌شده ساخته شد: {System.IO.Path.GetFileName(path)}";
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "خطا در مرتب‌سازی", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private string? AskOutputPath(string name)
    {
        var dialog = new SaveFileDialog { Title = "ذخیره نسخه جدید PDF", Filter = "PDF|*.pdf", DefaultExt = ".pdf", AddExtension = true, FileName = name, OverwritePrompt = true };
        return dialog.ShowDialog(this) == true ? dialog.FileName : null;
    }

    private sealed class WorkspaceViewModel : INotifyPropertyChanged
    {
        private PdfDocumentItem? _selectedDocument;
        public ObservableCollection<PdfDocumentItem> Documents { get; } = [];
        public ObservableCollection<PageItem> Pages { get; } = [];
        private string _status = "برای شروع، فایل‌های PDF را وارد کنید.";
        private System.Windows.Media.ImageSource? _previewImage;
        public System.Windows.Media.ImageSource? PreviewImage { get => _previewImage; set { _previewImage = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PreviewImage))); } }
        public string Status { get => _status; set { _status = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Status))); } }
        public PdfDocumentItem? SelectedDocument
        {
            get => _selectedDocument;
            set { if (ReferenceEquals(_selectedDocument, value)) return; _selectedDocument = value; LoadPages(); PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectedDocument))); }
        }
        public event PropertyChangedEventHandler? PropertyChanged;
        public void AddDocument(ImportedDocument doc) { var item = new PdfDocumentItem(doc); Documents.Add(item); SelectedDocument ??= item; }
        private void LoadPages()
        {
            Pages.Clear();
            if (_selectedDocument is null) return;
            using var pdf = PdfPigDocument.Open(_selectedDocument.Document.SourcePath);
            for (var i = 1; i <= pdf.NumberOfPages; i++)
            {
                var page = pdf.GetPage(i);
                Pages.Add(new PageItem(i, $"{page.Width:0.#} × {page.Height:0.#}"));
            }
        }
        public void NormalizePageNumbers() { for (var i = 0; i < Pages.Count; i++) Pages[i].PageNumber = i + 1; }
    }

    private sealed class PdfDocumentItem(ImportedDocument document)
    {
        public ImportedDocument Document { get; } = document;
        public string DisplayName => $"{Document.FileName} ({Document.PageCount} صفحه)";
        public override string ToString() => DisplayName;
    }

    private sealed class PageItem(int pageNumber, string pageSize) : INotifyPropertyChanged
    {
        private bool _isSelected;
        private int _pageNumber = pageNumber;
        public int PageNumber { get => _pageNumber; set { _pageNumber = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PageNumber))); } }
        public int SourcePageNumber { get; } = pageNumber;
        public string PageSize { get; } = pageSize;
        public string Status => IsSelected ? "انتخاب‌شده" : "—";
        public bool IsSelected { get => _isSelected; set { _isSelected = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected))); PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Status))); } }
        public event PropertyChangedEventHandler? PropertyChanged;
    }
}