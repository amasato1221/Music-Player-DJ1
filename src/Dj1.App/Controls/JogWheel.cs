using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using MusicSoftware.Shared.Avalonia.Theme;

namespace Dj1.App.Controls;

/// <summary>
/// ジョグ（F-16）。円と、再生位置に合わせて回る目印を描く。円をつかんで回すと、回した弧の長さ（ピクセル、右回りが正）を
/// <see cref="JogCommand"/> に渡し、離すと <see cref="JogEndCommand"/> を実行する。
/// </summary>
public sealed class JogWheel : Control
{
    /// <summary>目印の角度（度、上が 0・右回り）</summary>
    public static readonly StyledProperty<double> AngleProperty =
        AvaloniaProperty.Register<JogWheel, double>(nameof(Angle));

    /// <summary>目印と縁の色（デッキの色）</summary>
    public static readonly StyledProperty<IBrush?> AccentProperty =
        AvaloniaProperty.Register<JogWheel, IBrush?>(nameof(Accent));

    /// <summary>回したときの命令（引数は弧の長さの double）</summary>
    public static readonly StyledProperty<ICommand?> JogCommandProperty =
        AvaloniaProperty.Register<JogWheel, ICommand?>(nameof(JogCommand));

    /// <summary>離したときの命令</summary>
    public static readonly StyledProperty<ICommand?> JogEndCommandProperty =
        AvaloniaProperty.Register<JogWheel, ICommand?>(nameof(JogEndCommand));

    private double? _lastAngle;

    static JogWheel()
    {
        AffectsRender<JogWheel>(AngleProperty, AccentProperty);
    }

    /// <summary>目印の角度（度）</summary>
    public double Angle
    {
        get => GetValue(AngleProperty);
        set => SetValue(AngleProperty, value);
    }

    /// <summary>目印と縁の色</summary>
    public IBrush? Accent
    {
        get => GetValue(AccentProperty);
        set => SetValue(AccentProperty, value);
    }

    /// <summary>回したときの命令</summary>
    public ICommand? JogCommand
    {
        get => GetValue(JogCommandProperty);
        set => SetValue(JogCommandProperty, value);
    }

    /// <summary>離したときの命令</summary>
    public ICommand? JogEndCommand
    {
        get => GetValue(JogEndCommandProperty);
        set => SetValue(JogEndCommandProperty, value);
    }

    /// <summary>円の半径（幅と高さの小さい方の半分）</summary>
    public double Radius => Math.Min(Bounds.Width, Bounds.Height) / 2;

    /// <summary>円の大きさの下限（ピクセル）</summary>
    public const double MinDiameter = 48;

    /// <summary>円の大きさの上限（ピクセル）</summary>
    public const double MaxDiameter = 150;

    /// <summary>高さに合わせた正方形の大きさ（高さが決まっていなければ下限と上限の間の 76）。</summary>
    /// <param name="availableHeight">使える高さ</param>
    public static double DiameterFor(double availableHeight) =>
        double.IsInfinity(availableHeight) ? 76 : Math.Clamp(availableHeight, MinDiameter, MaxDiameter);

    /// <summary>中心から見た点の角度（度、上が 0・右回り、0〜360）。</summary>
    /// <param name="center">中心</param>
    /// <param name="p">点</param>
    public static double AngleOf(Point center, Point p)
    {
        double deg = Math.Atan2(p.X - center.X, center.Y - p.Y) * 180 / Math.PI;
        return deg < 0 ? deg + 360 : deg;
    }

    /// <summary>2 つの角度の差（度、-180〜180。0 度をまたいでも小さい方の回り方で数える）。</summary>
    /// <param name="from">前の角度</param>
    /// <param name="to">今の角度</param>
    public static double AngleDelta(double from, double to)
    {
        double d = (to - from) % 360;
        if (d > 180)
        {
            d -= 360;
        }
        else if (d < -180)
        {
            d += 360;
        }

        return d;
    }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        double d = DiameterFor(availableSize.Height);
        return new Size(d, d);
    }

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        double r = Radius;
        if (r <= 2)
        {
            return;
        }

        var center = new Point(Bounds.Width / 2, Bounds.Height / 2);
        var accent = Accent ?? ThemeBrushes.Accent;
        context.DrawEllipse(ThemeBrushes.SurfaceRaised, new Pen(accent, 2), center, r - 1, r - 1);
        context.DrawEllipse(ThemeBrushes.LcdBackground, null, center, r * 0.45, r * 0.45);
        double rad = Angle * Math.PI / 180;
        var dir = new Vector(Math.Sin(rad), -Math.Cos(rad));
        context.DrawLine(new Pen(accent, 3), center + (dir * r * 0.5), center + (dir * (r - 4)));
    }

    /// <inheritdoc />
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        e.Pointer.Capture(this);
        _lastAngle = AngleOf(Center, e.GetPosition(this));
        e.Handled = true;
    }

    /// <inheritdoc />
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_lastAngle is not double last)
        {
            return;
        }

        double now = AngleOf(Center, e.GetPosition(this));
        double arc = AngleDelta(last, now) * Math.PI / 180 * Radius;
        _lastAngle = now;
        if (JogCommand?.CanExecute(arc) == true)
        {
            JogCommand.Execute(arc);
        }
    }

    /// <inheritdoc />
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        e.Pointer.Capture(null);
        End();
    }

    /// <inheritdoc />
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        End();
    }

    private Point Center => new(Bounds.Width / 2, Bounds.Height / 2);

    private void End()
    {
        if (_lastAngle is not null)
        {
            _lastAngle = null;
            JogEndCommand?.Execute(null);
        }
    }
}
