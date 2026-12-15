using MusicSoftware.Core.ViewModels;

namespace Dj1.ViewModels;

/// <summary>
/// デッキ 1 台分の枠（v0.1 は「準備中」の枠だけ。中身は v0.2 のデッキ再生で入れる）。
/// ミキサーのチャンネルの枠も同じものを使う。
/// </summary>
public sealed class DeckSlotViewModel : ObservableObject
{
    private bool _isVisible;

    /// <summary>作成する。</summary>
    /// <param name="number">デッキ番号（1〜4）</param>
    public DeckSlotViewModel(int number)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(number, 4);
        Number = number;
    }

    /// <summary>デッキ番号（1〜4）</summary>
    public int Number { get; }

    /// <summary>表示名</summary>
    public string Title => $"デッキ {Number}";

    /// <summary>読み上げソフト用の名前</summary>
    public string AccessibleName => $"デッキ {Number}（準備中）";

    /// <summary>表示するか（2 デッキ表示ではデッキ 3・4 を隠す）</summary>
    public bool IsVisible
    {
        get => _isVisible;
        internal set => SetProperty(ref _isVisible, value);
    }
}
