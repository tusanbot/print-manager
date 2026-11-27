# PDF page workspace

The Windows desktop app includes a separate PDF workspace opened from the main window.

- Import multiple PDFs and inspect their page counts and page dimensions.
- Select pages, extract them to a new PDF, or remove them into a new PDF.
- Move pages up/down or drag a page row onto another row, then save the reordered sequence as a new PDF.
- Source files are never overwritten. Output paths must be new files; PDFsharp validates this before writing.
- Page rows currently show page number and dimensions; rendered thumbnails and drag-and-drop are not included yet.

The workspace uses PdfPig for inspection and PDFsharp for page operations. It does not claim that source PDF features such as forms, signatures, bookmarks, annotations, or embedded files are preserved by transformations.

## فیلتر انتخاب صفحات

در پنجره مدیریت PDF می‌توان محدوده‌های جداشده با ویرگول (مانند `1-3,5,8-10`)، همه/فرد/زوج، و ترتیب معکوس را ترکیب کرد. محدوده خالی یعنی کل سند؛ فیلتر فقط وضعیت انتخاب صفحات را تغییر می‌دهد و عملیات استخراج/حذف همچنان روی شماره صفحه منبع اجرا می‌شوند. شماره خارج از تعداد صفحات یا محدوده نامعتبر با پیام خطا رد می‌شود.
