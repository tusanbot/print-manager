using SkiaSharp;
using SkiaSharp.HarfBuzz;
using PdfSharp.Drawing;
using PrintManager.Documents.Rendering;
using PdfSharp.Pdf;

namespace PrintManager.Documents.Images;

/// <summary>Non-destructive raster editing. Always writes a new output file and never modifies the source.</summary>
public sealed class ImageProcessingService
{
    public void Process(string sourcePath, string outputPath, ImageProcessingOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        var source = Path.GetFullPath(sourcePath);
        var output = Path.GetFullPath(outputPath);
        if (!File.Exists(source)) throw new FileNotFoundException("Source image not found.", source);
        if (string.Equals(source, output, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Output must be a different file from the original.");
        if (File.Exists(output)) throw new IOException("Output file already exists.");
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);

        using var decoded = SKBitmap.Decode(source) ?? throw new InvalidDataException("Image could not be decoded.");
        cancellationToken.ThrowIfCancellationRequested();
        using var transformed = ApplyPerspectiveOrCrop(decoded, options);
        using var rotated = Rotate(transformed, options.RotationDegrees);
        using var adjusted = Adjust(rotated, options, cancellationToken);
        using var resized = ResizeToMillimetres(adjusted, options);
        using var canvasBitmap = new SKBitmap(resized.Info);
        using (var canvas = new SKCanvas(canvasBitmap))
        {
            canvas.DrawBitmap(resized, 0, 0);
            DrawOverlays(canvas, canvasBitmap.Width, canvasBitmap.Height, options);
        }
        cancellationToken.ThrowIfCancellationRequested();
        var format = Path.GetExtension(output).ToLowerInvariant() is ".jpg" or ".jpeg"
            ? SKEncodedImageFormat.Jpeg : SKEncodedImageFormat.Png;
        using var image = SKImage.FromBitmap(canvasBitmap);
        using var data = image.Encode(format, 94) ?? throw new InvalidOperationException("Image encoding failed.");
        using var stream = File.Create(output);
        data.SaveTo(stream);
    }


    public void CreateA4ContactSheet(string sourcePath, string outputPath, int copies, double gapMm, bool cropMarks) =>
        CreateA4ContactSheet([sourcePath], outputPath, copies, gapMm, cropMarks);

    /// <summary>Creates one A4 sheet containing each selected image the requested number of times.</summary>
    public void CreateA4ContactSheet(IEnumerable<string> sourcePaths, string outputPath, int copiesPerImage, double gapMm, bool cropMarks)
    {
        ArgumentNullException.ThrowIfNull(sourcePaths);
        var paths = sourcePaths.Select(path =>
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(path);
            var fullPath = Path.GetFullPath(path);
            if (!File.Exists(fullPath)) throw new FileNotFoundException("A contact-sheet image was not found.", fullPath);
            return fullPath;
        }).ToArray();
        if (paths.Length == 0) throw new ArgumentException("Select at least one image.", nameof(sourcePaths));
        if (paths.Distinct(StringComparer.OrdinalIgnoreCase).Count() != paths.Length)
            throw new ArgumentException("The same image cannot be included more than once.", nameof(sourcePaths));
        if (copiesPerImage is < 1 or > 100 || paths.Length * copiesPerImage > 100)
            throw new ArgumentOutOfRangeException(nameof(copiesPerImage), "The sheet can contain at most 100 image placements.");
        if (!double.IsFinite(gapMm) || gapMm is < 0 or > 50) throw new ArgumentOutOfRangeException(nameof(gapMm));
        var fullOutput = Path.GetFullPath(outputPath);
        if (paths.Contains(fullOutput, StringComparer.OrdinalIgnoreCase)) throw new IOException("Output must not overwrite a source image.");
        if (File.Exists(fullOutput)) throw new IOException("Output file already exists.");

        var images = new List<XImage>(paths.Length);
        try
        {
            foreach (var path in paths) images.Add(XImage.FromFile(path));
            using var document = new PdfDocument();
            var page = document.AddPage();
            page.Size = PdfSharp.PageSize.A4;
            const double pageWidth = 595.276;
            const double pageHeight = 841.89;
            const double margin = 24;
            var placements = paths.Length * copiesPerImage;
            var columns = (int)Math.Ceiling(Math.Sqrt(placements));
            var rows = (int)Math.Ceiling((double)placements / columns);
            var gap = gapMm * 72d / 25.4d;
            var cellWidth = (pageWidth - margin * 2 - gap * (columns - 1)) / columns;
            var cellHeight = (pageHeight - margin * 2 - gap * (rows - 1)) / rows;
            using var graphics = XGraphics.FromPdfPage(page);
            var pen = new XPen(XColors.Black, 0.45);
            const double mark = 7;
            for (var index = 0; index < placements; index++)
            {
                var image = images[index / copiesPerImage];
                var scale = Math.Min(cellWidth / image.PointWidth, cellHeight / image.PointHeight);
                var drawWidth = image.PointWidth * scale;
                var drawHeight = image.PointHeight * scale;
                var column = index % columns;
                var row = index / columns;
                var cellX = margin + column * (cellWidth + gap);
                var cellY = margin + row * (cellHeight + gap);
                var x = cellX + (cellWidth - drawWidth) / 2;
                var y = cellY + (cellHeight - drawHeight) / 2;
                graphics.DrawImage(image, x, y, drawWidth, drawHeight);
                if (!cropMarks) continue;
                graphics.DrawLine(pen, x - mark, y, x - 2, y);
                graphics.DrawLine(pen, x, y - mark, x, y - 2);
                graphics.DrawLine(pen, x + drawWidth + 2, y, x + drawWidth + mark, y);
                graphics.DrawLine(pen, x + drawWidth, y - mark, x + drawWidth, y - 2);
                graphics.DrawLine(pen, x - mark, y + drawHeight, x - 2, y + drawHeight);
                graphics.DrawLine(pen, x, y + drawHeight + 2, x, y + drawHeight + mark);
                graphics.DrawLine(pen, x + drawWidth + 2, y + drawHeight, x + drawWidth + mark, y + drawHeight);
                graphics.DrawLine(pen, x + drawWidth, y + drawHeight + 2, x + drawWidth, y + drawHeight + mark);
            }
            Directory.CreateDirectory(Path.GetDirectoryName(fullOutput)!);
            document.Save(fullOutput);
        }
        finally
        {
            foreach (var image in images) image.Dispose();
        }
    }

    private static SKBitmap ResizeToMillimetres(SKBitmap source, ImageProcessingOptions options)
    {
        if (options.OutputWidthMm is null && options.OutputHeightMm is null) return source.Copy();
        const double dpi = 300;
        var aspect = source.Width / (double)source.Height;
        var width = options.OutputWidthMm is null
            ? Math.Max(1, (int)Math.Round(options.OutputHeightMm!.Value / 25.4 * dpi * aspect))
            : Math.Max(1, (int)Math.Round(options.OutputWidthMm.Value / 25.4 * dpi));
        var height = options.OutputHeightMm is null
            ? Math.Max(1, (int)Math.Round(width / aspect))
            : Math.Max(1, (int)Math.Round(options.OutputHeightMm.Value / 25.4 * dpi));
        var resized = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(resized);
        canvas.Clear(SKColors.White);
        canvas.DrawBitmap(source, new SKRect(0, 0, width, height));
        return resized;
    }

    public static int EstimateDpi(int pixelWidth, int pixelHeight, double widthMm, double heightMm)
    {
        if (pixelWidth <= 0 || pixelHeight <= 0 || widthMm <= 0 || heightMm <= 0)
            throw new ArgumentOutOfRangeException(nameof(pixelWidth));
        var dpiX = pixelWidth / (widthMm / 25.4);
        var dpiY = pixelHeight / (heightMm / 25.4);
        return (int)Math.Floor(Math.Min(dpiX, dpiY));
    }

    private static SKBitmap ApplyPerspectiveOrCrop(SKBitmap source, ImageProcessingOptions options)
    {
        if (options.PerspectiveCorners is { Count: 4 } corners)
            return PerspectiveWarp(source, corners);
        if (options.Crop is not { } crop) return source.Copy();
        var rect = new SKRectI(
            Math.Clamp((int)Math.Round(crop.X * source.Width), 0, source.Width - 1),
            Math.Clamp((int)Math.Round(crop.Y * source.Height), 0, source.Height - 1),
            Math.Clamp((int)Math.Round((crop.X + crop.Width) * source.Width), 1, source.Width),
            Math.Clamp((int)Math.Round((crop.Y + crop.Height) * source.Height), 1, source.Height));
        if (rect.Width <= 0 || rect.Height <= 0) throw new ArgumentException("Crop rectangle is empty.");
        var cropped = new SKBitmap(rect.Width, rect.Height, source.ColorType, source.AlphaType);
        using (var canvas = new SKCanvas(cropped))
            canvas.DrawBitmap(source, rect, new SKRect(0, 0, rect.Width, rect.Height));
        return cropped;
    }

    private static SKBitmap PerspectiveWarp(SKBitmap source, IReadOnlyList<NormalizedPoint> corners)
    {
        var p = corners.Select(c => new SKPoint((float)(c.X * (source.Width - 1)), (float)(c.Y * (source.Height - 1)))).ToArray();
        var width = Math.Max(1, (int)Math.Round(Math.Max(Distance(p[0], p[1]), Distance(p[3], p[2]))));
        var height = Math.Max(1, (int)Math.Round(Math.Max(Distance(p[0], p[3]), Distance(p[1], p[2]))));
        var h = SolveHomography(p, width, height);
        var result = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var denominator = h[6] * x + h[7] * y + 1;
                if (Math.Abs(denominator) < 1e-8) { result.SetPixel(x, y, SKColors.White); continue; }
                var sx = (h[0] * x + h[1] * y + h[2]) / denominator;
                var sy = (h[3] * x + h[4] * y + h[5]) / denominator;
                var ix = (int)Math.Round(sx);
                var iy = (int)Math.Round(sy);
                result.SetPixel(x, y, ix >= 0 && iy >= 0 && ix < source.Width && iy < source.Height
                    ? source.GetPixel(ix, iy) : SKColors.White);
            }
        }
        return result;
    }

    private static double[] SolveHomography(IReadOnlyList<SKPoint> p, int width, int height)
    {
        var destination = new[] { new SKPoint(0,0), new SKPoint(width-1,0), new SKPoint(width-1,height-1), new SKPoint(0,height-1) };
        var matrix = new double[8,9];
        for (var i=0;i<4;i++)
        {
            var x=destination[i].X; var y=destination[i].Y; var u=p[i].X; var v=p[i].Y;
            var row=i*2;
            matrix[row,0]=x; matrix[row,1]=y; matrix[row,2]=1; matrix[row,6]=-u*x; matrix[row,7]=-u*y; matrix[row,8]=u;
            matrix[row+1,3]=x; matrix[row+1,4]=y; matrix[row+1,5]=1; matrix[row+1,6]=-v*x; matrix[row+1,7]=-v*y; matrix[row+1,8]=v;
        }
        for(var col=0;col<8;col++)
        {
            var pivot=col;
            for(var row=col+1;row<8;row++) if(Math.Abs(matrix[row,col])>Math.Abs(matrix[pivot,col])) pivot=row;
            if(Math.Abs(matrix[pivot,col])<1e-10) throw new ArgumentException("Perspective points are degenerate or overlap.");
            for(var k=col;k<9;k++) (matrix[col,k],matrix[pivot,k])=(matrix[pivot,k],matrix[col,k]);
            var divisor=matrix[col,col]; for(var k=col;k<9;k++) matrix[col,k]/=divisor;
            for(var row=0;row<8;row++) if(row!=col) { var factor=matrix[row,col]; for(var k=col;k<9;k++) matrix[row,k]-=factor*matrix[col,k]; }
        }
        return Enumerable.Range(0,8).Select(i=>matrix[i,8]).ToArray();
    }

    private static float Distance(SKPoint a, SKPoint b) => MathF.Sqrt(MathF.Pow(a.X-b.X,2)+MathF.Pow(a.Y-b.Y,2));

    private static SKBitmap Rotate(SKBitmap source, double degrees)
    {
        if (Math.Abs(degrees) < 0.001) return source.Copy();
        var radians = degrees * Math.PI / 180d;
        var width = (int)Math.Ceiling(Math.Abs(source.Width * Math.Cos(radians)) + Math.Abs(source.Height * Math.Sin(radians)));
        var height = (int)Math.Ceiling(Math.Abs(source.Width * Math.Sin(radians)) + Math.Abs(source.Height * Math.Cos(radians)));
        var result = new SKBitmap(Math.Max(1,width), Math.Max(1,height));
        using var canvas = new SKCanvas(result);
        canvas.Clear(SKColors.White);
        canvas.Translate(result.Width / 2f, result.Height / 2f);
        canvas.RotateDegrees((float)degrees);
        canvas.Translate(-source.Width / 2f, -source.Height / 2f);
        canvas.DrawBitmap(source, 0, 0);
        return result;
    }

    private static SKBitmap Adjust(SKBitmap source, ImageProcessingOptions options, CancellationToken token)
    {
        var result = new SKBitmap(source.Info);
        for (var y=0;y<source.Height;y++)
        {
            token.ThrowIfCancellationRequested();
            for(var x=0;x<source.Width;x++)
            {
                var c=source.GetPixel(x,y);
                var r=Transform(c.Red,options); var g=Transform(c.Green,options); var b=Transform(c.Blue,options);
                if(options.CleanScan)
                {
                    var luminance=0.2126*r+0.7152*g+0.0722*b;
                    var value=luminance>=options.CleanScanThreshold?255:0;
                    r=g=b=value;
                }
                result.SetPixel(x,y,new SKColor((byte)Math.Clamp(r,0,255),(byte)Math.Clamp(g,0,255),(byte)Math.Clamp(b,0,255),c.Alpha));
            }
        }
        if(options.Sharpness<=0) return result;
        using var sharpened = new SKBitmap(result.Info);
        var amount=options.Sharpness;
        for(var y=1;y<result.Height-1;y++)
        {
            token.ThrowIfCancellationRequested();
            for(var x=1;x<result.Width-1;x++)
            {
                var c=result.GetPixel(x,y); var n=result.GetPixel(x,y-1); var s=result.GetPixel(x,y+1);
                var e=result.GetPixel(x+1,y); var w=result.GetPixel(x-1,y);
                byte Channel(byte center,byte a,byte b,byte d,byte f)=>(byte)Math.Clamp(center*(1+4*amount)-(a+b+d+f)*amount,0,255);
                sharpened.SetPixel(x,y,new SKColor(Channel(c.Red,n.Red,s.Red,e.Red,w.Red),Channel(c.Green,n.Green,s.Green,e.Green,w.Green),Channel(c.Blue,n.Blue,s.Blue,e.Blue,w.Blue),c.Alpha));
            }
        }
        for (var x = 0; x < result.Width; x++)
        {
            sharpened.SetPixel(x, 0, result.GetPixel(x, 0));
            sharpened.SetPixel(x, result.Height - 1, result.GetPixel(x, result.Height - 1));
        }
        for (var y = 0; y < result.Height; y++)
        {
            sharpened.SetPixel(0, y, result.GetPixel(0, y));
            sharpened.SetPixel(result.Width - 1, y, result.GetPixel(result.Width - 1, y));
        }
        result.Dispose();
        return sharpened.Copy();
    }

    private static double Transform(byte value, ImageProcessingOptions options)
    {
        var adjusted=(value-127.5)*options.Contrast+127.5+options.Brightness*255;
        return adjusted;
    }

    private static void DrawOverlays(SKCanvas canvas, int width, int height, ImageProcessingOptions options)
    {
        foreach (var mask in options.Masks)
        {
            using var paint = new SKPaint { Color = SKColor.Parse(mask.Color), Style = SKPaintStyle.Fill };
            canvas.DrawRect(new SKRect((float)(mask.X * width), (float)(mask.Y * height),
                (float)((mask.X + mask.Width) * width), (float)((mask.Y + mask.Height) * height)), paint);
        }
        if (!string.IsNullOrWhiteSpace(options.WatermarkText))
            DrawLabel(canvas, width, height, options.WatermarkText, options.WatermarkColor,
                options.WatermarkFontSize, options.WatermarkPlacement, ImageOverlayBackground.None, "#00000000");
        if (!string.IsNullOrWhiteSpace(options.PageNumberFormat))
        {
            var label = options.PageNumberFormat.Replace("{page}",
                options.PageNumber.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
            DrawLabel(canvas, width, height, label, options.PageNumberColor, options.PageNumberFontSize,
                options.PageNumberPlacement, options.PageNumberBackground, options.PageNumberBackgroundColor);
        }
    }

    private static void DrawLabel(SKCanvas canvas, int width, int height, string text, string color,
        double fontSize, ImageOverlayPlacement placement, ImageOverlayBackground background, string backgroundColor)
    {
        using var typeface = PersianTextRenderer.CreateTypeface();
        using var paint = new SKPaint { Color = SKColor.Parse(color), IsAntialias = true };
        using var font = new SKFont(typeface, (float)fontSize);
        using var shaper = new SKShaper(typeface);
        var textWidth = Math.Abs(shaper.Shape(text, font).Width);
        var padding = (float)Math.Max(6, fontSize * 0.3);
        var x = placement switch
        {
            ImageOverlayPlacement.TopLeft or ImageOverlayPlacement.BottomLeft => padding,
            ImageOverlayPlacement.TopRight or ImageOverlayPlacement.BottomRight => width - padding - textWidth,
            _ => (width - textWidth) / 2f
        };
        var baseline = placement switch
        {
            ImageOverlayPlacement.TopLeft or ImageOverlayPlacement.TopRight => padding + (float)fontSize,
            ImageOverlayPlacement.Center => height / 2f,
            _ => height - padding
        };
        if (x < 0 || x + textWidth > width || baseline - fontSize < 0 || baseline > height)
            throw new ArgumentException("Overlay text does not fit inside the output image. Reduce font size or choose another placement.");
        if (background != ImageOverlayBackground.None)
        {
            using var bg = new SKPaint { Color = SKColor.Parse(backgroundColor), Style = SKPaintStyle.Fill, IsAntialias = true };
            var rect = new SKRect(x - padding, baseline - (float)fontSize - padding,
                x + textWidth + padding, baseline + padding * 0.5f);
            if (background == ImageOverlayBackground.Circle) canvas.DrawOval(rect, bg);
            else canvas.DrawRoundRect(rect, padding * 0.35f, padding * 0.35f, bg);
        }
        canvas.DrawShapedText(shaper, text, x, baseline, SKTextAlign.Left, font, paint);
    }
}

