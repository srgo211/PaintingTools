using OpenCvSharp;
using PaintingTools.Abstractions;
using System.Diagnostics;

namespace PaintingTools.OpenCv;

/// <summary>Обрезает картину из изображения и сохраняет результат в файл, используя OpenCvSharp.</summary>
public sealed class OpenCvPaintingCropper : IPaintingCropper
{
    private readonly Action<string>? _logInfo;
    private readonly Action<string>? _logError;

    /// <summary>Создаёт обрезчик картины с опциональными коллбэками логирования.</summary>
    public OpenCvPaintingCropper(Action<string>? logInfo = null, Action<string>? logError = null)
    {
        _logInfo = logInfo;
        _logError = logError;
    }

    /// <summary>Загружает изображение из файла, находит область картины и сохраняет обрезку в outputPathFile.</summary>
    public void CropFileToFile(string inputPathFile, string outputPathFile, CropOptions options)
    {
        if (string.IsNullOrWhiteSpace(inputPathFile))
            throw new ArgumentException("Путь к изображению не задан.", nameof(inputPathFile));

        if (!File.Exists(inputPathFile))
            throw new FileNotFoundException("Файл изображения не найден.", inputPathFile);

        if (string.IsNullOrWhiteSpace(outputPathFile))
            throw new ArgumentException("Путь для сохранения не задан.", nameof(outputPathFile));

        if (options is null)
            throw new ArgumentNullException(nameof(options));
             

        using Mat src = Cv2.ImRead(inputPathFile, ImreadModes.Color);

        if (src.Empty())
            throw new InvalidOperationException("Не удалось прочитать изображение.");

        if (src.Width < 80 || src.Height < 80)
            throw new InvalidOperationException("Слишком маленькое изображение для надёжной детекции.");

        // 0) Поиск прямоугольника (алгоритм с альфой/trim и отдачей PNG-байтов).
        byte[] res1 = ExtractPaintingByRectangle(src, options.TrimAlphaThreshold, options.TrimPaddingPx);
        if (res1.Length != 0)
        {
            EnsureOutputDirectoryExists(outputPathFile);
            File.WriteAllBytes(outputPathFile, res1);
            LogInfo($"Обработали алгоритмом 1 --> {inputPathFile}");
            return;
        }


        var marginRatio = Math.Clamp(options.MarginRatio, 0.0, 0.15);

        // 1) Контуры -> аппроксимация -> выбор лучшего кандидата.
        Rect? rectFromContours = TryDetectByContours(src);

        // 2) Проверяем результат на "подозрительность"; при необходимости включаем fallback по проекциям.
        Rect rect = rectFromContours is null || IsSuspicious(src, rectFromContours.Value)
            ? DetectByGradientProjections(src)
            : rectFromContours.Value;

        // 3.1) “Дощёлкивание” границ после первичной детекции.
        rect = RefineRectEdgesByLocalGradients(src, rect, searchPx: options.RefineSearchPx);

        // 4) Добавляем запас (margin) как долю от меньшей стороны.
        int marginPx = (int)Math.Round(Math.Min(src.Width, src.Height) * marginRatio, MidpointRounding.AwayFromZero);

        // Расширяем прямоугольник и ограничиваем его границами изображения.
        rect = ExpandAndClamp(rect, marginPx, new Rect(0, 0, src.Width, src.Height));

        if (rect.Width < 10 || rect.Height < 10)
            throw new InvalidOperationException("Получилась слишком маленькая область после расчётов.");

        InfoToLog(rect);

        using var cropped = new Mat(src, rect);

        EnsureOutputDirectoryExists(outputPathFile);

        if (!Cv2.ImWrite(outputPathFile, cropped))
            throw new IOException("Не удалось сохранить результат (ImWrite вернул false).");

        LogInfo($"Обработали алгоритмом 2 --> {inputPathFile}");
    }

    /// <summary>Печатает в лог координаты области обрезки в формате L/T/R/B и размер W×H.</summary>
    private void InfoToLog(Rect rect)
    {
        int l = rect.X;
        int t = rect.Y;
        int r = rect.X + rect.Width;
        int b = rect.Y + rect.Height;

        LogInfo($"Координаты кропа:\nL: {l}\nT: {t}\nR: {r}\nB: {b}");
        LogInfo($"Размер (W×H): {rect.Width}×{rect.Height}");
    }

    /// <summary>Уточняет границы прямоугольника по локальным пикам градиента в окне ±searchPx.</summary>
    private static Rect RefineRectEdgesByLocalGradients(Mat src, Rect rect, int searchPx = 60)
    {
        using var gray = new Mat();
        Cv2.CvtColor(src, gray, ColorConversionCodes.BGR2GRAY);

        using var blurred = new Mat();
        Cv2.GaussianBlur(gray, blurred, new Size(5, 5), 0);

        using var dx = new Mat();
        using var dy = new Mat();
        Cv2.Sobel(blurred, dx, MatType.CV_32F, 1, 0, ksize: 3);
        Cv2.Sobel(blurred, dy, MatType.CV_32F, 0, 1, ksize: 3);

        using var absDx = new Mat();
        using var absDy = new Mat();
        Cv2.ConvertScaleAbs(dx, absDx);
        Cv2.ConvertScaleAbs(dy, absDy);

        int y0 = (int)Math.Round(src.Height * 0.10);
        int y1 = (int)Math.Round(src.Height * 0.90);
        int x0 = (int)Math.Round(src.Width * 0.10);
        int x1 = (int)Math.Round(src.Width * 0.90);

        using var absDxRoi = new Mat(absDx, new Rect(0, y0, src.Width, Math.Max(1, y1 - y0)));
        using var absDyRoi = new Mat(absDy, new Rect(x0, 0, Math.Max(1, x1 - x0), src.Height));

        using var colSum = new Mat(); // 1 x W
        using var rowSum = new Mat(); // H x 1
        Cv2.Reduce(absDxRoi, colSum, ReduceDimension.Row, ReduceTypes.Sum, MatType.CV_32F);
        Cv2.Reduce(absDyRoi, rowSum, ReduceDimension.Column, ReduceTypes.Sum, MatType.CV_32F);

        Cv2.GaussianBlur(colSum, colSum, new Size(1, 51), 0);
        Cv2.GaussianBlur(rowSum, rowSum, new Size(51, 1), 0);

        int l0 = rect.X;
        int r0 = rect.X + rect.Width;
        int t0 = rect.Y;
        int b0 = rect.Y + rect.Height;

        int L = ArgMaxInRange1xW(colSum, l0 - searchPx, l0 + searchPx);
        int R = ArgMaxRightmostNearPeak1xW(colSum, r0 - searchPx, r0 + searchPx, nearRatio: 0.97f);

        int T = ArgMaxInRangeHx1(rowSum, t0 - searchPx, t0 + searchPx);
        int B = ArgMaxInRangeHx1(rowSum, b0 - searchPx, b0 + searchPx);

        L = Math.Clamp(L, 0, src.Width - 2);

        R += 5; // “страховочный” сдвиг
        R = Math.Clamp(R, L + 1, src.Width);

        T = Math.Clamp(T, 0, src.Height - 2);
        B = Math.Clamp(B, T + 1, src.Height);

        return new Rect(L, T, R - L, B - T);
    }

    /// <summary>Пытается найти прямоугольник картины по контурам (Canny + морфология + выбор кандидата).</summary>
    private static Rect? TryDetectByContours(Mat src)
    {
        using var gray = new Mat();
        Cv2.CvtColor(src, gray, ColorConversionCodes.BGR2GRAY);

        using var blurred = new Mat();
        Cv2.GaussianBlur(gray, blurred, new Size(5, 5), 0);

        using var edges = new Mat();
        Cv2.Canny(blurred, edges, threshold1: 50, threshold2: 160);

        using var kernel = Cv2.GetStructuringElement(MorphShapes.Rect, new Size(7, 7));
        using var morphed = new Mat();
        Cv2.MorphologyEx(edges, morphed, MorphTypes.Close, kernel, iterations: 3);
        Cv2.Dilate(morphed, morphed, kernel, iterations: 1);

        Cv2.FindContours(morphed, out Point[][] contours, out _, RetrievalModes.External, ContourApproximationModes.ApproxSimple);
        if (contours.Length == 0)
            return null;

        Rect? candidate = FindBestCenteredQuad(contours, src.Width, src.Height);
        if (candidate is not null)
            return candidate.Value;

        return FindLargestContourRect(contours);
    }

    /// <summary>Из списка контуров выбирает лучший 4-угольник по площади и близости к центру.</summary>
    private static Rect? FindBestCenteredQuad(Point[][] contours, int width, int height)
    {
        double imgArea = (double)width * height;
        var imgCenter = new Point2d(width / 2.0, height / 2.0);
        double diag = Math.Sqrt((double)width * width + (double)height * height);

        Rect? bestRect = null;
        double bestScore = double.NegativeInfinity;

        foreach (var contour in contours)
        {
            double area = Cv2.ContourArea(contour);
            if (area < imgArea * 0.12)
                continue;

            double peri = Cv2.ArcLength(contour, true);
            var approx = Cv2.ApproxPolyDP(contour, epsilon: 0.02 * peri, closed: true);

            if (approx.Length != 4 || !Cv2.IsContourConvex(approx))
                continue;

            Rect rect = Cv2.BoundingRect(approx);
            double rectArea = (double)rect.Width * rect.Height;
            double areaNorm = rectArea / imgArea;

            double aspect = rect.Width / (double)rect.Height;
            if (aspect < 0.35 || aspect > 3.0)
                continue;

            var rectCenter = new Point2d(rect.X + rect.Width / 2.0, rect.Y + rect.Height / 2.0);
            double distNorm = Distance(rectCenter, imgCenter) / diag;

            double score = areaNorm - 1.0 * distNorm;

            if (score > bestScore)
            {
                bestScore = score;
                bestRect = rect;
            }
        }

        return bestRect;
    }

    /// <summary>Возвращает bounding box самого большого контура как запасной вариант.</summary>
    private static Rect? FindLargestContourRect(Point[][] contours)
    {
        Rect? best = null;
        double bestArea = 0;

        foreach (var contour in contours)
        {
            Rect rect = Cv2.BoundingRect(contour);
            double area = (double)rect.Width * rect.Height;

            if (area > bestArea)
            {
                bestArea = area;
                best = rect;
            }
        }

        return best;
    }

    /// <summary>Проверяет, выглядит ли найденный прямоугольник подозрительным по размеру, центру и покрытию.</summary>
    private static bool IsSuspicious(Mat src, Rect rect)
    {
        double imgArea = (double)src.Width * src.Height;
        double rectArea = (double)rect.Width * rect.Height;

        if (rectArea < imgArea * 0.30)
            return true;

        double imgCx = src.Width / 2.0;
        double imgCy = src.Height / 2.0;
        double rCx = rect.X + rect.Width / 2.0;
        double rCy = rect.Y + rect.Height / 2.0;

        double diag = Math.Sqrt((double)src.Width * src.Width + (double)src.Height * src.Height);
        double dist = Math.Sqrt((rCx - imgCx) * (rCx - imgCx) + (rCy - imgCy) * (rCy - imgCy)) / diag;

        if (dist > 0.07)
            return true;

        if (rect.Width < src.Width * 0.55 || rect.Height < src.Height * 0.55)
            return true;

        return false;
    }

    /// <summary>Определяет прямоугольник картины по проекциям градиента (Sobel → Reduce → пики).</summary>
    private static Rect DetectByGradientProjections(Mat src)
    {
        using var gray = new Mat();
        Cv2.CvtColor(src, gray, ColorConversionCodes.BGR2GRAY);

        using var blurred = new Mat();
        Cv2.GaussianBlur(gray, blurred, new Size(5, 5), 0);

        using var dx = new Mat();
        using var dy = new Mat();
        Cv2.Sobel(blurred, dx, MatType.CV_32F, 1, 0, ksize: 3);
        Cv2.Sobel(blurred, dy, MatType.CV_32F, 0, 1, ksize: 3);

        using var absDx = new Mat();
        using var absDy = new Mat();
        Cv2.ConvertScaleAbs(dx, absDx);
        Cv2.ConvertScaleAbs(dy, absDy);

        int y0 = (int)Math.Round(src.Height * 0.10);
        int y1 = (int)Math.Round(src.Height * 0.90);
        int x0 = (int)Math.Round(src.Width * 0.10);
        int x1 = (int)Math.Round(src.Width * 0.90);

        using var absDxRoi = new Mat(absDx, new Rect(0, y0, src.Width, Math.Max(1, y1 - y0)));
        using var absDyRoi = new Mat(absDy, new Rect(x0, 0, Math.Max(1, x1 - x0), src.Height));

        using var colSum = new Mat(); // 1 x W
        using var rowSum = new Mat(); // H x 1
        Cv2.Reduce(absDxRoi, colSum, ReduceDimension.Row, ReduceTypes.Sum, MatType.CV_32F);
        Cv2.Reduce(absDyRoi, rowSum, ReduceDimension.Column, ReduceTypes.Sum, MatType.CV_32F);

        Cv2.GaussianBlur(colSum, colSum, new Size(1, 51), 0);
        Cv2.GaussianBlur(rowSum, rowSum, new Size(51, 1), 0);

        int L = ArgMaxInRange1xW(colSum, (int)(src.Width * 0.02), (int)(src.Width * 0.48));
        int R = ArgMaxInRange1xW(colSum, (int)(src.Width * 0.52), (int)(src.Width * 0.98));
        int T = ArgMaxInRangeHx1(rowSum, (int)(src.Height * 0.02), (int)(src.Height * 0.48));
        int B = ArgMaxInRangeHx1(rowSum, (int)(src.Height * 0.52), (int)(src.Height * 0.98));

        if (R <= L + 20 || B <= T + 20)
            throw new InvalidOperationException("Не удалось надёжно выделить прямоугольник картины (границы неадекватны).");

        return new Rect(L, T, R - L, B - T);
    }

    /// <summary>Находит индекс максимума в 1×W матрице в диапазоне [from..to].</summary>
    private static int ArgMaxInRange1xW(Mat row1xW, int fromInclusive, int toInclusive)
    {
        fromInclusive = Math.Clamp(fromInclusive, 0, row1xW.Cols - 1);
        toInclusive = Math.Clamp(toInclusive, 0, row1xW.Cols - 1);
        if (toInclusive < fromInclusive) (fromInclusive, toInclusive) = (toInclusive, fromInclusive);

        int bestIdx = fromInclusive;
        float bestVal = float.MinValue;

        for (int x = fromInclusive; x <= toInclusive; x++)
        {
            float v = row1xW.At<float>(0, x);
            if (v > bestVal)
            {
                bestVal = v;
                bestIdx = x;
            }
        }

        return bestIdx;
    }

    /// <summary>Находит индекс максимума в H×1 матрице в диапазоне [from..to].</summary>
    private static int ArgMaxInRangeHx1(Mat colHx1, int fromInclusive, int toInclusive)
    {
        fromInclusive = Math.Clamp(fromInclusive, 0, colHx1.Rows - 1);
        toInclusive = Math.Clamp(toInclusive, 0, colHx1.Rows - 1);
        if (toInclusive < fromInclusive) (fromInclusive, toInclusive) = (toInclusive, fromInclusive);

        int bestIdx = fromInclusive;
        float bestVal = float.MinValue;

        for (int y = fromInclusive; y <= toInclusive; y++)
        {
            float v = colHx1.At<float>(y, 0);
            if (v > bestVal)
            {
                bestVal = v;
                bestIdx = y;
            }
        }

        return bestIdx;
    }

    /// <summary>Возвращает самый правый индекс среди значений, близких к максимуму, в 1×W матрице.</summary>
    private static int ArgMaxRightmostNearPeak1xW(Mat row1xW, int fromInclusive, int toInclusive, float nearRatio = 0.98f)
    {
        fromInclusive = Math.Clamp(fromInclusive, 0, row1xW.Cols - 1);
        toInclusive = Math.Clamp(toInclusive, 0, row1xW.Cols - 1);
        if (toInclusive < fromInclusive) (fromInclusive, toInclusive) = (toInclusive, fromInclusive);

        float maxVal = float.MinValue;
        for (int x = fromInclusive; x <= toInclusive; x++)
            maxVal = Math.Max(maxVal, row1xW.At<float>(0, x));

        float threshold = maxVal * nearRatio;

        for (int x = toInclusive; x >= fromInclusive; x--)
        {
            float v = row1xW.At<float>(0, x);
            if (v >= threshold)
                return x;
        }

        return ArgMaxInRange1xW(row1xW, fromInclusive, toInclusive);
    }

    /// <summary>Расширяет прямоугольник на marginPx со всех сторон и ограничивает его в пределах bounds.</summary>
    private static Rect ExpandAndClamp(Rect rect, int marginPx, Rect bounds)
    {
        int x = rect.X - marginPx;
        int y = rect.Y - marginPx;
        int w = rect.Width + marginPx * 2;
        int h = rect.Height + marginPx * 2;

        x = Math.Clamp(x, bounds.X, bounds.Right);
        y = Math.Clamp(y, bounds.Y, bounds.Bottom);

        int right = Math.Clamp(x + w, bounds.X, bounds.Right);
        int bottom = Math.Clamp(y + h, bounds.Y, bounds.Bottom);

        w = Math.Max(1, right - x);
        h = Math.Max(1, bottom - y);

        return new Rect(x, y, w, h);
    }

    /// <summary>Вычисляет евклидово расстояние между двумя точками.</summary>
    private static double Distance(Point2d a, Point2d b)
    {
        double dx = a.X - b.X;
        double dy = a.Y - b.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    /// <summary>Ищет четырёхугольник картины и возвращает PNG с альфа-каналом или пустой массив.</summary>
    private static byte[] ExtractPaintingByRectangle(Mat img, byte trimAlphaThreshold, int trimPaddingPx)
    {
        if (img.Empty())
            throw new ArgumentException("Не удалось декодировать изображение (неподдерживаемый формат или повреждённые данные).", nameof(img));

        int h = img.Rows;
        int w = img.Cols;

        using var gray = new Mat();
        Cv2.CvtColor(img, gray, ColorConversionCodes.BGR2GRAY);

        using var clahe = Cv2.CreateCLAHE(clipLimit: 2.0, tileGridSize: new Size(8, 8));
        using var grayClahe = new Mat();
        clahe.Apply(gray, grayClahe);

        using var blur = new Mat();
        Cv2.GaussianBlur(grayClahe, blur, new Size(5, 5), sigmaX: 0);

        using var edges = new Mat();
        Cv2.Canny(blur, edges, threshold1: 50, threshold2: 150);

        using var kernel5 = new Mat(new Size(5, 5), MatType.CV_8UC1, Scalar.All(1));
        using var edgesDilated = new Mat();
        using var edgesClosed = new Mat();
        Cv2.Dilate(edges, edgesDilated, kernel5, iterations: 2);
        Cv2.Erode(edgesDilated, edgesClosed, kernel5, iterations: 1);

        Cv2.FindContours(
            image: edgesClosed,
            contours: out Point[][] contours,
            hierarchy: out _,
            mode: RetrievalModes.External,
            method: ContourApproximationModes.ApproxSimple);

        Point[]? bestQuad = null;
        double bestScore = double.NegativeInfinity;

        double centerX = w / 2.0;
        double centerY = h / 2.0;
        double minArea = 0.15 * w * h;

        foreach (var cnt in contours)
        {
            double area = Cv2.ContourArea(cnt);
            if (area < minArea)
                continue;

            double peri = Cv2.ArcLength(cnt, closed: true);
            Point[] approx = Cv2.ApproxPolyDP(cnt, epsilon: 0.02 * peri, closed: true);

            if (approx.Length != 4)
                continue;

            if (!Cv2.IsContourConvex(approx))
                continue;

            Rect rect = Cv2.BoundingRect(approx);
            double rectArea = (double)rect.Width * rect.Height;
            if (rectArea <= 0)
                continue;

            double rectangularity = area / rectArea;
            if (rectangularity < 0.85)
                continue;

            double cx = rect.X + rect.Width / 2.0;
            double cy = rect.Y + rect.Height / 2.0;
            double dx = cx - centerX;
            double dy = cy - centerY;
            double centerDist = Math.Sqrt(dx * dx + dy * dy);

            double score = area - centerDist * 0.5;

            if (score > bestScore)
            {
                bestScore = score;
                bestQuad = approx;
            }
        }

        bestQuad ??= FallbackRectByProjection(img);

        if (bestQuad is null)
            return Array.Empty<byte>();

        using var mask = new Mat(new Size(w, h), MatType.CV_8UC1, Scalar.All(0));
        Cv2.FillConvexPoly(mask, bestQuad, Scalar.All(255));

        using var bgra = new Mat();
        Cv2.CvtColor(img, bgra, ColorConversionCodes.BGR2BGRA);

        Cv2.InsertChannel(mask, bgra, 3);

        using var trimmed = TrimTransparentBorder(bgra, alphaThreshold: trimAlphaThreshold, padding: trimPaddingPx);

        if (!Cv2.ImEncode(".png", trimmed, out var pngBytes))
            return Array.Empty<byte>();

        return pngBytes;
    }

    /// <summary>Обрезает прозрачные поля по альфа-каналу у BGRA-изображения и возвращает новый Mat.</summary>
    private static Mat TrimTransparentBorder(Mat bgra, byte alphaThreshold = 1, int padding = 0)
    {
        if (bgra is null) throw new ArgumentNullException(nameof(bgra));
        if (bgra.Empty()) throw new ArgumentException("Пустая матрица изображения.", nameof(bgra));
        if (bgra.Type() != MatType.CV_8UC4)
            throw new ArgumentException("Ожидается изображение BGRA (CV_8UC4).", nameof(bgra));
        if (padding < 0)
            throw new ArgumentOutOfRangeException(nameof(padding), "Padding не может быть отрицательным.");

        using var alpha = new Mat();
        Cv2.ExtractChannel(bgra, alpha, 3);

        using var alphaMask = new Mat();
        Cv2.Threshold(alpha, alphaMask, alphaThreshold, 255, ThresholdTypes.Binary);

        using var nonZero = new Mat();
        Cv2.FindNonZero(alphaMask, nonZero);

        if (nonZero.Empty())
            return bgra.Clone();

        Rect rect = Cv2.BoundingRect(nonZero);

        rect = ExpandAndClamp(rect, padding, bgra.Cols, bgra.Rows);

        using var roi = new Mat(bgra, rect);
        return roi.Clone();
    }

    /// <summary>Расширяет прямоугольник на padding и ограничивает его границами изображения.</summary>
    private static Rect ExpandAndClamp(Rect rect, int padding, int width, int height)
    {
        int x = Math.Max(0, rect.X - padding);
        int y = Math.Max(0, rect.Y - padding);

        int right = Math.Min(width, rect.Right + padding);
        int bottom = Math.Min(height, rect.Bottom + padding);

        int w = Math.Max(1, right - x);
        int h = Math.Max(1, bottom - y);

        return new Rect(x, y, w, h);
    }

    /// <summary>Находит прямоугольник через проекции градиента, устойчиво к тексту/водяным знакам.</summary>
    private static Point[]? FallbackRectByProjection(Mat imgBgr)
    {
        int h = imgBgr.Rows;
        int w = imgBgr.Cols;

        using var gray = new Mat();
        Cv2.CvtColor(imgBgr, gray, ColorConversionCodes.BGR2GRAY);

        using var gradX = new Mat();
        using var gradY = new Mat();
        Cv2.Sobel(gray, gradX, MatType.CV_32F, 1, 0, ksize: 3);
        Cv2.Sobel(gray, gradY, MatType.CV_32F, 0, 1, ksize: 3);

        using var grad = new Mat();
        Cv2.Magnitude(gradX, gradY, grad);

        using var gradNorm = new Mat();
        Cv2.Normalize(grad, gradNorm, 0, 255, NormTypes.MinMax);

        using var gradU8 = new Mat();
        gradNorm.ConvertTo(gradU8, MatType.CV_8UC1);

        using var bw = new Mat();
        Cv2.Threshold(gradU8, bw, thresh: 30, maxval: 255, ThresholdTypes.Binary);

        using var openKernel = new Mat(new Size(3, 3), MatType.CV_8UC1, Scalar.All(1));
        using var opened = new Mat();
        Cv2.MorphologyEx(bw, opened, MorphTypes.Open, openKernel);

        using var closeKernel = new Mat(new Size(15, 15), MatType.CV_8UC1, Scalar.All(1));
        using var closed = new Mat();
        Cv2.MorphologyEx(opened, closed, MorphTypes.Close, closeKernel);

        using var main = KeepLargestConnectedComponent(closed);
        if (main.Empty())
            return null;

        using var projX = new Mat();
        using var projY = new Mat();

        Cv2.Reduce(main, projX, ReduceDimension.Row, rtype: ReduceTypes.Sum, dtype: MatType.CV_32S);
        Cv2.Reduce(main, projY, ReduceDimension.Column, rtype: ReduceTypes.Sum, dtype: MatType.CV_32S);

        Cv2.MinMaxLoc(projX, out _, out double maxX);
        Cv2.MinMaxLoc(projY, out _, out double maxY);

        const double k = 0.05;
        int thresholdX = (int)Math.Ceiling(maxX * k);
        int thresholdY = (int)Math.Ceiling(maxY * k);

        if (!TryFindFirstLastAboveThreshold(projX, w, thresholdX, out int x0, out int x1))
            return null;

        if (!TryFindFirstLastAboveThreshold(projY, h, thresholdY, out int y0, out int y1))
            return null;

        double areaRatio = ((x1 - x0) * (double)(y1 - y0)) / (w * (double)h);
        if (areaRatio < 0.2 || areaRatio > 0.9)
            return null;

        return new[]
        {
            new Point(x0, y0),
            new Point(x1, y0),
            new Point(x1, y1),
            new Point(x0, y1),
        };
    }

    /// <summary>Ищет первые и последние индексы, где проекция превышает threshold.</summary>
    private static bool TryFindFirstLastAboveThreshold(Mat projection, int length, int threshold, out int first, out int last)
    {
        first = -1;
        last = -1;

        bool isRow = projection.Rows == 1;

        for (int i = 0; i < length; i++)
        {
            int v = isRow
                ? projection.At<int>(0, i)
                : projection.At<int>(i, 0);

            if (v > threshold)
            {
                if (first < 0) first = i;
                last = i;
            }
        }

        return first >= 0 && last > first;
    }

    /// <summary>Возвращает маску крупнейшей связной компоненты бинарного изображения (0/255).</summary>
    private static Mat KeepLargestConnectedComponent(Mat binaryU8)
    {
        if (binaryU8.Empty())
            return new Mat();

        using var bin = new Mat();
        if (binaryU8.Type() != MatType.CV_8UC1)
            binaryU8.ConvertTo(bin, MatType.CV_8UC1);
        else
            binaryU8.CopyTo(bin);

        Cv2.Threshold(bin, bin, 0, 255, ThresholdTypes.Binary);

        using var labels = new Mat();
        using var stats = new Mat();
        using var centroids = new Mat();

        int numLabels = Cv2.ConnectedComponentsWithStats(
            image: bin,
            labels: labels,
            stats: stats,
            centroids: centroids,
            connectivity: PixelConnectivity.Connectivity8);

        if (numLabels <= 1)
            return new Mat();

        int areaCol = (int)ConnectedComponentsTypes.Area;

        int bestLabel = 1;
        int bestArea = stats.At<int>(1, areaCol);

        for (int i = 2; i < numLabels; i++)
        {
            int area = stats.At<int>(i, areaCol);
            if (area > bestArea)
            {
                bestArea = area;
                bestLabel = i;
            }
        }

        var mask = new Mat();
        Cv2.Compare(labels, bestLabel, mask, CmpType.EQ);
        return mask;
    }

    /// <summary>Создаёт директорию под outputPath, если её ещё нет.</summary>
    private static void EnsureOutputDirectoryExists(string outputPath)
    {
        var dir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);
    }

    /// <summary>Записывает информационное сообщение через логгер или Console.</summary>
    private void LogInfo(string message)
    {
        if (_logInfo is not null)
            _logInfo(message);
        else
            Debug.WriteLine(message);
    }

    /// <summary>Записывает сообщение об ошибке через логгер или Console.Error.</summary>
    private void LogError(string message)
    {
        if (_logError is not null)
            _logError(message);
        else
            Debug.WriteLine(message);
    }
}
