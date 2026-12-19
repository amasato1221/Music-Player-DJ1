using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Dj1.Analysis.Models;
using Dj1.App.Converters;
using Dj1.ViewModels;
using MusicSoftware.Core.Theme;
using MusicSoftware.Shared.Avalonia.Theme;

namespace Dj1.App.Controls;

/// <summary>
/// デッキの全体波形に重ねる、解析の結果の絵（詳細設計書 8 章 WaveformControl の全体波形の分）。
/// - 解析の波形（低・中・高の 3 帯域）があれば、1 色の全体波形の上に色分けした波形を描く（再生済みの側は暗くする）。
/// - 拍の線があれば、小節（4 拍）ごとに縦の線を描く。線の間が狭すぎるときは 2 倍ずつ間引く。
/// マウスは下の全体波形（クリックで移動）に通す（画面では IsHitTestVisible を偽にして使う）。
/// </summary>
public sealed class BandWaveformView : Control
{
    /// <summary>解析の波形（null なら波形は描かない）</summary>
    public static readonly StyledProperty<WaveformData?> WaveformProperty =
        AvaloniaProperty.Register<BandWaveformView, WaveformData?>(nameof(Waveform));

    /// <summary>拍の線（null なら線は描かない）</summary>
    public static readonly StyledProperty<BeatGrid?> GridProperty =
        AvaloniaProperty.Register<BandWaveformView, BeatGrid?>(nameof(Grid));

    /// <summary>曲の長さ（秒）</summary>
    public static readonly StyledProperty<double> DurationProperty =
        AvaloniaProperty.Register<BandWaveformView, double>(nameof(Duration));

    /// <summary>再生位置（0〜1）</summary>
    public static readonly StyledProperty<double> ProgressProperty =
        AvaloniaProperty.Register<BandWaveformView, double>(nameof(Progress));

    /// <summary>ループの始め（0〜1。終わり以上ならループは描かない）</summary>
    public static readonly StyledProperty<double> LoopStartProperty =
        AvaloniaProperty.Register<BandWaveformView, double>(nameof(LoopStart));

    /// <summary>ループの終わり（0〜1）</summary>
    public static readonly StyledProperty<double> LoopEndProperty =
        AvaloniaProperty.Register<BandWaveformView, double>(nameof(LoopEnd));

    /// <summary>キュー点の印（ホットキューはその色、メモリーキューは白）</summary>
    public static readonly StyledProperty<IReadOnlyList<CueMark>?> CueMarksProperty =
        AvaloniaProperty.Register<BandWaveformView, IReadOnlyList<CueMark>?>(nameof(CueMarks));

    /// <summary>キュー点の印の三角の幅（ピクセル）</summary>
    public const double CueMarkWidth = 7;

    /// <summary>1 本の線に入れる拍の数（小節＝4 拍）</summary>
    public const int BeatsPerBar = 4;

    /// <summary>線と線の間の最小の幅（ピクセル。これより狭ければ間引く）</summary>
    public const double MinLineSpacing = 8;

    /// <summary>低域の色（赤みの橙）</summary>
    public static readonly ThemeColor LowColor = ThemeColor.FromHex("#E0643D");

    /// <summary>中域の色（緑）</summary>
    public static readonly ThemeColor MidColor = ThemeColor.FromHex("#5CC98B");

    /// <summary>高域の色（水色）</summary>
    public static readonly ThemeColor HighColor = ThemeColor.FromHex("#7CC8F2");

    private static readonly IBrush LowBrush = ThemeBrushes.Create(LowColor);
    private static readonly IBrush MidBrush = ThemeBrushes.Create(MidColor);
    private static readonly IBrush HighBrush = ThemeBrushes.Create(HighColor);
    // 変更できない筆を使う（画面のスレッド以外で作られても描ける）
    private static readonly IBrush PlayedShade = new ImmutableSolidColorBrush(Colors.Black, 0.45);
    private static readonly IPen BarPen = new ImmutablePen(new ImmutableSolidColorBrush(Colors.White, 0.35), 1);
    private static readonly IPen CursorPen = ThemeBrushes.CreatePen(DawPalette.Playhead, 1.5);
    private static readonly IBrush LoopBrush = new ImmutableSolidColorBrush(Color.FromRgb(0x5C, 0xC9, 0x8B), 0.3);
    private static readonly IPen LoopPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromRgb(0x5C, 0xC9, 0x8B)), 1);

    static BandWaveformView()
    {
        AffectsRender<BandWaveformView>(WaveformProperty, GridProperty, DurationProperty, ProgressProperty, LoopStartProperty, LoopEndProperty, CueMarksProperty);
    }

    /// <summary>解析の波形</summary>
    public WaveformData? Waveform
    {
        get => GetValue(WaveformProperty);
        set => SetValue(WaveformProperty, value);
    }

    /// <summary>拍の線</summary>
    public BeatGrid? Grid
    {
        get => GetValue(GridProperty);
        set => SetValue(GridProperty, value);
    }

    /// <summary>曲の長さ（秒）</summary>
    public double Duration
    {
        get => GetValue(DurationProperty);
        set => SetValue(DurationProperty, value);
    }

    /// <summary>再生位置（0〜1）</summary>
    public double Progress
    {
        get => GetValue(ProgressProperty);
        set => SetValue(ProgressProperty, value);
    }

    /// <summary>キュー点の印</summary>
    public IReadOnlyList<CueMark>? CueMarks
    {
        get => GetValue(CueMarksProperty);
        set => SetValue(CueMarksProperty, value);
    }

    /// <summary>
    /// キュー点の印の三角（上の辺から下向き）。位置は 0〜1 に収める。
    /// </summary>
    /// <param name="progress">位置（0〜1）</param>
    /// <param name="width">描く幅</param>
    public static (Point Left, Point Right, Point Tip) CueTriangle(double progress, double width)
    {
        double x = Math.Clamp(progress, 0, 1) * width;
        double half = CueMarkWidth / 2;
        return (new Point(x - half, 0), new Point(x + half, 0), new Point(x, CueMarkWidth));
    }

    /// <summary>ループの始め（0〜1）</summary>
    public double LoopStart
    {
        get => GetValue(LoopStartProperty);
        set => SetValue(LoopStartProperty, value);
    }

    /// <summary>ループの終わり（0〜1）</summary>
    public double LoopEnd
    {
        get => GetValue(LoopEndProperty);
        set => SetValue(LoopEndProperty, value);
    }

    /// <summary>
    /// ループの範囲を描く四角（始め・終わりは 0〜1 に収め、細すぎれば 2 ピクセルにする）。終わりが始め以下なら null。
    /// </summary>
    /// <param name="start">始め（0〜1）</param>
    /// <param name="end">終わり（0〜1）</param>
    /// <param name="size">描く大きさ</param>
    public static Rect? LoopRect(double start, double end, Size size)
    {
        if (!(end > start))
        {
            return null;
        }

        double x0 = Math.Clamp(start, 0, 1) * size.Width;
        double x1 = Math.Clamp(end, 0, 1) * size.Width;
        return new Rect(x0, 0, Math.Max(2, x1 - x0), size.Height);
    }

    /// <summary>
    /// 小節の線を置く横位置を求める。長さ・幅がなければ空。曲の頭より前・終わりより後ろの線は置かない。
    /// </summary>
    /// <param name="grid">拍の線</param>
    /// <param name="duration">曲の長さ（秒）</param>
    /// <param name="width">幅（ピクセル）</param>
    public static IReadOnlyList<double> BarLinePositions(BeatGrid grid, double duration, double width)
    {
        ArgumentNullException.ThrowIfNull(grid);
        var xs = new List<double>();
        if (!(duration > 0) || !(width > 0))
        {
            return xs;
        }

        long beats = BeatsPerBar;
        while (grid.BeatSeconds * beats / duration * width < MinLineSpacing)
        {
            beats *= 2;
        }

        for (long n = 0; ; n += beats)
        {
            double t = grid.TimeOfBeat(n);
            if (t > duration)
            {
                break;
            }

            xs.Add(t / duration * width);
        }

        return xs;
    }

    /// <summary>
    /// 1 列分（波形の点の範囲）の各帯域の一番大きい値（0〜1）を求める。範囲が空なら 0。
    /// </summary>
    /// <param name="values">帯域の点（0〜255）</param>
    /// <param name="start">最初の点</param>
    /// <param name="end">最後の点の次</param>
    public static double PeakOf(IReadOnlyList<byte> values, int start, int end)
    {
        ArgumentNullException.ThrowIfNull(values);
        int peak = 0;
        for (int i = Math.Max(0, start); i < Math.Min(values.Count, end); i++)
        {
            peak = Math.Max(peak, values[i]);
        }

        return peak / 255.0;
    }

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        var area = new Rect(Bounds.Size);
        double cursorX = Math.Clamp(Progress, 0, 1) * area.Width;
        WaveformData? wave = Waveform;
        if (wave is { Count: > 0 })
        {
            // 幅が 1 ピクセルに満たなければ列は描かない（背景と暗くする分だけ）
            context.DrawRectangle(ThemeBrushes.LcdBackground, null, area);
            double mid = area.Height / 2;
            int columns = (int)area.Width;
            for (int x = 0; x < columns; x++)
            {
                int start = (int)((long)x * wave.Count / columns);
                int end = Math.Max(start + 1, (int)((long)(x + 1) * wave.Count / columns));

                // 低域を一番大きく後ろに、中域・高域を前に重ねる
                DrawColumn(context, LowBrush, x, mid, PeakOf(wave.Low, start, end));
                DrawColumn(context, MidBrush, x, mid, PeakOf(wave.Mid, start, end) * 0.75);
                DrawColumn(context, HighBrush, x, mid, PeakOf(wave.High, start, end) * 0.5);
            }

            context.DrawRectangle(PlayedShade, null, new Rect(0, 0, cursorX, area.Height));
            context.DrawLine(CursorPen, new Point(cursorX, 0), new Point(cursorX, area.Height));
        }

        if (Grid is BeatGrid grid)
        {
            foreach (double x in BarLinePositions(grid, Duration, area.Width))
            {
                context.DrawLine(BarPen, new Point(x, 0), new Point(x, area.Height));
            }
        }

        if (LoopRect(LoopStart, LoopEnd, area.Size) is Rect loop)
        {
            context.DrawRectangle(LoopBrush, LoopPen, loop);
        }

        foreach (var mark in CueMarks ?? [])
        {
            var (left, right, tip) = CueTriangle(mark.Progress, area.Width);
            var geometry = new PolylineGeometry([left, right, tip], true);
            context.DrawGeometry(CueBrushConverter.For(mark.Color) ?? Brushes.White, null, geometry);
        }
    }

    private static void DrawColumn(DrawingContext context, IBrush brush, int x, double mid, double value)
    {
        double h = Math.Max(0.5, value * mid);
        context.DrawRectangle(brush, null, new Rect(x, mid - h, 1, h * 2));
    }
}
