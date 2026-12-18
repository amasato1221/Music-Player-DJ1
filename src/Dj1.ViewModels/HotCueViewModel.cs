using MusicSoftware.Core.ViewModels;

namespace Dj1.ViewModels;

/// <summary>
/// ホットキューのボタン 1 つ（F-19、A〜H）。押すと、置いてあればその位置から再生、無ければ今の位置に置く。
/// </summary>
public sealed class HotCueViewModel : ObservableObject
{
    private double? _position;

    /// <summary>作成する。</summary>
    /// <param name="slot">番号（1〜8）</param>
    /// <param name="press">押したとき</param>
    /// <param name="delete">消すとき</param>
    internal HotCueViewModel(int slot, Action<HotCueViewModel> press, Action<HotCueViewModel> delete)
    {
        Slot = slot;
        PressCommand = new RelayCommand(() => press(this));
        DeleteCommand = new RelayCommand(() => delete(this), () => IsSet);
    }

    /// <summary>番号（1〜8）</summary>
    public int Slot { get; }

    /// <summary>表示（A〜H）</summary>
    public string Label => ((char)('A' + Slot - 1)).ToString();

    /// <summary>色の番号（0〜7、番号ごと）</summary>
    public int Color => Slot - 1;

    /// <summary>置いてある位置（秒。無ければ null）</summary>
    public double? Position
    {
        get => _position;
        internal set
        {
            if (SetProperty(ref _position, value))
            {
                OnPropertyChanged(nameof(IsSet));
                OnPropertyChanged(nameof(ShownColor));
                OnPropertyChanged(nameof(ToolTip));
                DeleteCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>ボタンに塗る色の番号（置いてあれば <see cref="Color"/>、空きなら -1）</summary>
    public int ShownColor => IsSet ? Color : -1;

    /// <summary>置いてあるか</summary>
    public bool IsSet => _position is not null;

    /// <summary>説明（置いてあれば位置）</summary>
    public string ToolTip => _position is double p
        ? $"ホットキュー {Label}（{DeckSlotViewModel.FormatTime(p)}）。押すとここから再生、右クリックで消す"
        : $"ホットキュー {Label}（空き）。押すと今の位置に置く";

    /// <summary>押す</summary>
    public RelayCommand PressCommand { get; }

    /// <summary>消す</summary>
    public RelayCommand DeleteCommand { get; }
}

/// <summary>全体波形に描くキュー点の印。</summary>
/// <param name="Progress">位置（0〜1）</param>
/// <param name="Color">ホットキューの色の番号（0〜7）。メモリーキューは -1</param>
public readonly record struct CueMark(double Progress, int Color);
