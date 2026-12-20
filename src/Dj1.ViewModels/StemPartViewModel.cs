using Dj1.Library.Models;
using MusicSoftware.Core.ViewModels;

namespace Dj1.ViewModels;

/// <summary>
/// デッキのパート欄の 1 パート（F-22。ボーカル・ドラム・ベース・その他）。音量（0〜1）とミュート。
/// 値を変えるとデッキのパートの音量（ミュート中は 0）を決め直す。
/// </summary>
public sealed class StemPartViewModel : ObservableObject
{
    private readonly Action<int, float> _apply;
    private double _level = 1;
    private bool _isMuted;
    private bool _isAvailable;

    /// <summary>作成する。</summary>
    /// <param name="index">パートの番号（0=ボーカル、1=ドラム、2=ベース、3=その他）</param>
    /// <param name="apply">デッキの音量を決める処理（番号・音量）</param>
    internal StemPartViewModel(int index, Action<int, float> apply)
    {
        Index = index;
        Kind = StemPartKinds.All[index];
        _apply = apply;
        ToggleMuteCommand = new RelayCommand(() => IsMuted = !IsMuted, () => IsAvailable);
    }

    /// <summary>パートの番号</summary>
    public int Index { get; }

    /// <summary>種類（<see cref="StemPartKinds"/>）</summary>
    public string Kind { get; }

    /// <summary>表示名（ボーカルなど）</summary>
    public string Name => StemPartKinds.DisplayName(Kind);

    /// <summary>ボタンの短い表示（Vo・Dr・Ba・他）</summary>
    public string ShortLabel => Index switch
    {
        0 => "Vo",
        1 => "Dr",
        2 => "Ba",
        _ => "他",
    };

    /// <summary>音量（0〜1）</summary>
    public double Level
    {
        get => _level;
        set
        {
            if (SetProperty(ref _level, double.IsNaN(value) ? 1 : Math.Clamp(value, 0, 1)))
            {
                Apply();
            }
        }
    }

    /// <summary>ミュート中か</summary>
    public bool IsMuted
    {
        get => _isMuted;
        set
        {
            if (SetProperty(ref _isMuted, value))
            {
                OnPropertyChanged(nameof(IsOn));
                OnPropertyChanged(nameof(IsLit));
                OnPropertyChanged(nameof(AccessibleName));
                Apply();
            }
        }
    }

    /// <summary>鳴っているか（ミュートの反対）</summary>
    public bool IsOn => !_isMuted;

    /// <summary>ボタンを点けるか（パートがあって鳴っているとき）</summary>
    public bool IsLit => _isAvailable && !_isMuted;

    /// <summary>載っている曲にこのパートがあるか（無ければボタンを灰色にする）</summary>
    public bool IsAvailable
    {
        get => _isAvailable;
        internal set
        {
            if (SetProperty(ref _isAvailable, value))
            {
                OnPropertyChanged(nameof(IsLit));
                ToggleMuteCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>読み上げ用の名前（例「ボーカル（ミュート中）」）</summary>
    public string AccessibleName => _isMuted ? $"{Name}（ミュート中）" : Name;

    /// <summary>ミュートを切り替える</summary>
    public RelayCommand ToggleMuteCommand { get; }

    /// <summary>音量 1・ミュートなしに戻す（新しい曲を載せるとき）。</summary>
    internal void Reset()
    {
        Level = 1;
        IsMuted = false;
        Apply();
    }

    private void Apply() => _apply(Index, _isMuted ? 0f : (float)_level);
}
