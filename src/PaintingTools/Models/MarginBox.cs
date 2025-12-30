using System;
using System.Collections.Generic;
using System.Text;

namespace PaintingTools.Models;

public sealed record MarginBox
{
    public int Left { get; init; }
    public int Top { get; init; }
    public int Right { get; init; }
    public int Bottom { get; init; }
}

public sealed record SettingsMargin
{
    public required MarginBox TopLeft { get; init; }
    public required MarginBox TopRight { get; init; }
    public required MarginBox BottomLeft { get; init; }
    public required MarginBox BottomRight { get; init; }
}
