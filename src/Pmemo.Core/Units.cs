// 役割: 単位換算（mm・pt・DIP）と用紙寸法。画面に依存しない。
using Pmemo.Core.Models;

namespace Pmemo.Core;

/// <summary>紙面上の位置（DIP）。</summary>
public readonly record struct PagePoint(double X, double Y);

/// <summary>紙面上の大きさ（DIP）。</summary>
public readonly record struct PageSize(double Width, double Height);

public static class Units
{
    /// <summary>WPFの長さの単位（1/96インチ）あたりのmm換算。</summary>
    public const double DipPerMm = 96.0 / 25.4;
    public const double DipPerPoint = 96.0 / 72.0;

    public const double A4Width = 210 * DipPerMm;
    public const double A4Height = 297 * DipPerMm;

    public const double DefaultFontPoints = 10.5;

    public static double PointsToDip(double points) => points * DipPerPoint;
    public static double DipToPoints(double dip) => dip / DipPerPoint;

    public static PageSize PageSizeOf(PageOrientation orientation) =>
        orientation == PageOrientation.Portrait
            ? new PageSize(A4Width, A4Height)
            : new PageSize(A4Height, A4Width);
}
