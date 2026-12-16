using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

namespace Dj1.App.Controls;

/// <summary>
/// 押している間だけ働くボタン（CUE）。押した瞬間に <see cref="PressCommand"/>、離したとき（ほかへ取られたときも）に
/// <see cref="ReleaseCommand"/> を実行する。見た目はふつうのボタンと同じ。
/// </summary>
public sealed class HoldButton : Button
{
    /// <summary>押したときの命令</summary>
    public static readonly StyledProperty<ICommand?> PressCommandProperty =
        AvaloniaProperty.Register<HoldButton, ICommand?>(nameof(PressCommand));

    /// <summary>離したときの命令</summary>
    public static readonly StyledProperty<ICommand?> ReleaseCommandProperty =
        AvaloniaProperty.Register<HoldButton, ICommand?>(nameof(ReleaseCommand));

    private bool _holding;

    /// <summary>押したときの命令</summary>
    public ICommand? PressCommand
    {
        get => GetValue(PressCommandProperty);
        set => SetValue(PressCommandProperty, value);
    }

    /// <summary>離したときの命令</summary>
    public ICommand? ReleaseCommand
    {
        get => GetValue(ReleaseCommandProperty);
        set => SetValue(ReleaseCommandProperty, value);
    }

    /// <summary>押している最中か</summary>
    public bool IsHolding => _holding;

    /// <inheritdoc />
    protected override Type StyleKeyOverride => typeof(Button);

    /// <inheritdoc />
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!_holding && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            _holding = true;
            PressCommand?.Execute(null);
        }
    }

    /// <inheritdoc />
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        Release();
    }

    /// <inheritdoc />
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        Release();
    }

    private void Release()
    {
        if (_holding)
        {
            _holding = false;
            ReleaseCommand?.Execute(null);
        }
    }
}
