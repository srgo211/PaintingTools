using OpenCvSharp;
using PaintingTools.Abstractions;
using PaintingTools.Models;

namespace PaintingTools.OpenCv;

/// <summary>Разрезает изображение на части и сохраняет их в папку, используя OpenCvSharp.</summary>
public sealed class OpenCvImageSplitter : IImageSplitter
{
    /// <summary>Разрезает изображение и возвращает пути к сохранённым файлам.</summary>
    public IReadOnlyList<string> SplitToFourAndSave(string inputImagePath, string outputFolder, int marginPx)
    {
        if (string.IsNullOrWhiteSpace(inputImagePath))
            throw new ArgumentException("Путь к изображению не задан.", nameof(inputImagePath));

        if (!File.Exists(inputImagePath))
            throw new FileNotFoundException("Файл изображения не найден.", inputImagePath);

        if (string.IsNullOrWhiteSpace(outputFolder))
            throw new ArgumentException("Папка для сохранения не задана.", nameof(outputFolder));

        if (marginPx < 0)
            throw new ArgumentOutOfRangeException(nameof(marginPx), marginPx, "marginPx не может быть отрицательным.");

        if(!Directory.Exists(outputFolder))
            Directory.CreateDirectory(outputFolder);

        using var src = Cv2.ImRead(inputImagePath, ImreadModes.Color);
        if (src.Empty())
            throw new InvalidOperationException("Не удалось прочитать изображение (пустая матрица).");

        if (src.Width < 2 || src.Height < 2)
            throw new InvalidOperationException("Слишком маленькое изображение для разрезания на 4 части.");

        int w = src.Width;
        int h = src.Height;

        int midX = w / 2;
        int midY = h / 2;

        // Отступ marginPx со всех сторон каждой части; сейчас включён только TL (как в вашем коде).
        var rois = new[]
        {
            new Roi("2", CreateRectLtrb(l: marginPx, t: marginPx, r: midX - marginPx, b: midY - marginPx)),         
            new Roi("3", CreateRectLtrb(l: midX + marginPx, t: marginPx, r: w - marginPx, b: midY - marginPx)),
            new Roi("4", CreateRectLtrb(l: marginPx, t: midY + marginPx, r: midX - marginPx, b: h - marginPx)),
            new Roi("5", CreateRectLtrb(l: midX + marginPx, t: midY + marginPx, r: w - marginPx, b: h - marginPx)),
        };

        foreach (var roi in rois)
        {
            if (roi.Rect.Width <= 1 || roi.Rect.Height <= 1)
            {
                throw new InvalidOperationException(
                    "Слишком большой marginPx или слишком маленькое изображение.\n" +
                    $"marginPx={marginPx}, изображение={w}x{h}, область={roi.Name}, размер={roi.Rect.Width}x{roi.Rect.Height}");
            }
        }

        string ext = NormalizeExtension(Path.GetExtension(inputImagePath));
        string baseName = Path.GetFileNameWithoutExtension(inputImagePath);

        var savedPaths = new List<string>(capacity: 4);

        foreach (var roi in rois)
        {
            string outPath = Path.Combine(outputFolder, $"{roi.Name}{ext}");

            using var view = new Mat(src, roi.Rect);
            using var piece = view.Clone();

            if (!Cv2.ImWrite(outPath, piece))
                throw new IOException($"Не удалось сохранить файл: {outPath}");

            savedPaths.Add(outPath);
        }

        return savedPaths;
    }

    public IReadOnlyList<string> SplitToFourAndSave(string inputImagePath, string outputFolder, SettingsMargin margin)
    {
        if (string.IsNullOrWhiteSpace(inputImagePath))
            throw new ArgumentException("Путь к изображению не задан.", nameof(inputImagePath));

        if (!File.Exists(inputImagePath))
            throw new FileNotFoundException("Файл изображения не найден.", inputImagePath);

        if (string.IsNullOrWhiteSpace(outputFolder))
            throw new ArgumentException("Папка для сохранения не задана.", nameof(outputFolder));

        ArgumentNullException.ThrowIfNull(margin);

        Directory.CreateDirectory(outputFolder);

        using var src = Cv2.ImRead(inputImagePath, ImreadModes.Color);
        if (src.Empty())
            throw new InvalidOperationException("Не удалось прочитать изображение.");

        int w = src.Width;
        int h = src.Height;

        if (w < 2 || h < 2)
            throw new InvalidOperationException("Слишком маленькое изображение.");

        int midX = w / 2;
        int midY = h / 2;

        // --- 1. БАЗОВЫЕ ЧАСТИ (строго 2×2) ---
        var parts = new[]
        {
            CreatePart("2", new Rect(0,      0,      midX,        midY),       margin.TopLeft),
            CreatePart("3", new Rect(midX,   0,      w - midX,   midY),        margin.TopRight),
            CreatePart("4", new Rect(0,      midY,   midX,       h - midY),    margin.BottomLeft),
            CreatePart("5", new Rect(midX,   midY,   w - midX,   h - midY),    margin.BottomRight),
        };

        var extension = NormalizeExtension(Path.GetExtension(inputImagePath));
        var savedPaths = new List<string>(capacity: 4);

        foreach (var part in parts)
        {
            if (part.Rect.Width <= 1 || part.Rect.Height <= 1)
            {
                throw new InvalidOperationException(
                    $"Некорректные margin для части {part.Name}: " +
                    $"размер области {part.Rect.Width}x{part.Rect.Height}");
            }

            string outPath = Path.Combine(outputFolder, part.Name + extension);

            using var view = new Mat(src, part.Rect);
            using var piece = view.Clone();

            if (!Cv2.ImWrite(outPath, piece))
                throw new IOException($"Не удалось сохранить файл: {outPath}");

            savedPaths.Add(outPath);
        }

        return savedPaths;
    }

    private static Part CreatePart(string name, Rect baseRect, MarginBox m)
    {
        if (m.Left < 0 || m.Top < 0 || m.Right < 0 || m.Bottom < 0)
            throw new InvalidOperationException($"Отступы для части {name} не могут быть отрицательными.");

        var rect = new Rect(
            X: baseRect.X + m.Left,
            Y: baseRect.Y + m.Top,
            Width:  baseRect.Width - m.Left - m.Right,
            Height: baseRect.Height - m.Top - m.Bottom
        );

        return new Part(name, rect);
    }

    private readonly record struct Part(string Name, Rect Rect);



    /// <summary>Преобразует границы Left/Top/Right/Bottom в Rect(x,y,width,height).</summary>
    private static Rect CreateRectLtrb(int l, int t, int r, int b)
    {
        int width = r - l;
        int height = b - t;

        if (width <= 0 || height <= 0)
            return new Rect(l, t, 0, 0);

        return new Rect(l, t, width, height);
    }

    /// <summary>Нормализует расширение файла, гарантируя ведущую точку и значение по умолчанию.</summary>
    private static string NormalizeExtension(string? ext)
    {
        if (string.IsNullOrWhiteSpace(ext))
            return ".png";

        return ext.StartsWith('.') ? ext : "." + ext;
    }

    /// <summary>Описывает именованную область ROI для разрезания.</summary>
    private readonly record struct Roi(string Name, Rect Rect);
}
