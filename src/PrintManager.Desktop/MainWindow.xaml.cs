using System.Windows;
using Microsoft.Win32;
using MessageBox = System.Windows.MessageBox;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;
using SaveFileDialog = Microsoft.Win32.SaveFileDialog;
using PrintManager.Desktop.ViewModels;
namespace PrintManager.Desktop;
public partial class MainWindow : Window
{
 private readonly MainViewModel _viewModel = new();
 public MainWindow() { InitializeComponent(); DataContext = _viewModel; }
 private void OpenPdfWorkspace_Click(object sender, RoutedEventArgs e) => new PdfWorkspaceWindow { Owner = this }.ShowDialog();
 private void OpenPrintPreparation_Click(object sender, RoutedEventArgs e) => new PrintJobPreparationWindow { Owner = this }.ShowDialog();
 private async void ImportImages_Click(object sender, RoutedEventArgs e)
 {
  var dialog = new OpenFileDialog { Title = "انتخاب تصاویر", Filter = "تصاویر پشتیبانی‌شده|*.jpg;*.jpeg;*.png|JPEG|*.jpg;*.jpeg|PNG|*.png", Multiselect = true, CheckFileExists = true };
  if (dialog.ShowDialog(this) != true) return;
  try { IsEnabled = false; await _viewModel.ImportImagesAsync(dialog.FileNames); }
  catch (Exception ex) { MessageBox.Show(this, ex.Message, "خطا در ورود تصاویر", MessageBoxButton.OK, MessageBoxImage.Error); }
  finally { IsEnabled = true; }
 }
 private void ExportPdf_Click(object sender, RoutedEventArgs e)
 {
  if (_viewModel.Images.Count == 0) { MessageBox.Show(this, "ابتدا حداقل یک تصویر وارد کنید.", "تصویری وجود ندارد", MessageBoxButton.OK, MessageBoxImage.Information); return; }
  var dialog = new SaveFileDialog { Title = "ذخیره فایل PDF", Filter = "PDF|*.pdf", DefaultExt = ".pdf", AddExtension = true, FileName = "print-manager-images.pdf", OverwritePrompt = true };
  if (dialog.ShowDialog(this) != true) return;
  try { IsEnabled = false; _viewModel.ExportPdf(dialog.FileName); MessageBox.Show(this, "فایل PDF با موفقیت ساخته شد.", "عملیات موفق", MessageBoxButton.OK, MessageBoxImage.Information); }
  catch (Exception ex) { MessageBox.Show(this, ex.Message, "خطا در ساخت PDF", MessageBoxButton.OK, MessageBoxImage.Error); }
  finally { IsEnabled = true; }
 }
}