namespace PaintingTools;

/// <summary>Опции для обрезки картины.</summary>
public sealed record CropOptions(double MarginRatio)
{
    /// <summary>Отступ как доля от меньшей стороны кадра.</summary>
    public double MarginRatio { get; init; } = MarginRatio;

    /// <summary>Ширина окна поиска в пикселях для уточнения границ.</summary>
    public int RefineSearchPx { get; init; } = 60;

    /// <summary>Порог альфы для Trim прозрачных областей.</summary>
    public byte TrimAlphaThreshold { get; init; } = 1;

    /// <summary>Padding в пикселях при Trim по альфе.</summary>
    public int TrimPaddingPx { get; init; } = 2;
}

