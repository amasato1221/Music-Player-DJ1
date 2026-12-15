using Dj1.Engine.Fx;
using MusicSoftware.Core.ViewModels;

namespace Dj1.ViewModels;

/// <summary>エフェクトの種類の選択肢（一覧に出す名前付き）。</summary>
/// <param name="Type">種類</param>
/// <param name="Name">表示名</param>
public sealed record FxTypeOption(FxType Type, string Name)
{
    /// <summary>選べる種類の一覧</summary>
    public static IReadOnlyList<FxTypeOption> All { get; } = FxCatalog.Types.Select(t => new FxTypeOption(t, FxCatalog.Name(t))).ToArray();

    /// <inheritdoc />
    public override string ToString() => Name;
}

/// <summary>エフェクトの枠 1 つの画面の中身（種類とつまみ）。</summary>
public sealed class FxSlotViewModel : ObservableObject
{
    private readonly FxSlot _slot;

    /// <summary>作成する。</summary>
    /// <param name="slot">エンジンの枠</param>
    /// <param name="unitNumber">系統の番号</param>
    /// <param name="index">枠の番号（1〜3）</param>
    public FxSlotViewModel(FxSlot slot, int unitNumber, int index)
    {
        _slot = slot ?? throw new ArgumentNullException(nameof(slot));
        AccessibleName = $"FX{unitNumber} の {index} つ目";
    }

    /// <summary>読み上げソフト用の名前</summary>
    public string AccessibleName { get; }

    /// <summary>選べる種類</summary>
    public IReadOnlyList<FxTypeOption> Options => FxTypeOption.All;

    /// <summary>選んでいる種類</summary>
    public FxTypeOption? Selected
    {
        get => Options.First(o => o.Type == _slot.Type);
        set
        {
            // 一覧が空になったときなどの null は無視する
            var type = value?.Type ?? _slot.Type;
            if (type != _slot.Type)
            {
                _slot.Type = type;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsActive));
            }
        }
    }

    /// <summary>種類が「なし」でないか（つまみを使えるか）</summary>
    public bool IsActive => _slot.Type != FxType.None;

    /// <summary>つまみ（0〜1）</summary>
    public double Amount
    {
        get => _slot.Amount;
        set
        {
            float before = _slot.Amount;
            _slot.Amount = (float)value;
            if (_slot.Amount != before)
            {
                OnPropertyChanged();
            }
        }
    }
}

/// <summary>エフェクトの系統 1 つ（FX1・FX2）の画面の中身（F-35）。</summary>
public sealed class FxUnitViewModel : ObservableObject
{
    private readonly FxUnit _unit;

    /// <summary>作成する。</summary>
    /// <param name="unit">エンジンの系統</param>
    public FxUnitViewModel(FxUnit unit)
    {
        _unit = unit ?? throw new ArgumentNullException(nameof(unit));
        Slots = unit.Slots.Select((s, i) => new FxSlotViewModel(s, unit.Number, i + 1)).ToArray();
        ToggleOnCommand = new RelayCommand(() => On = !On);
        BeatDownCommand = new RelayCommand(() => BeatIndex--, () => BeatIndex > 0);
        BeatUpCommand = new RelayCommand(() => BeatIndex++, () => BeatIndex < FxCatalog.Beats.Count - 1);
        ToggleTargetCommand = new RelayCommand(
            p =>
            {
                _ = TryParseTarget(p, out var target);
                _unit.ToggleTarget(target);
                RaiseTargets();
            },
            p => TryParseTarget(p, out _));
    }

    /// <summary>表示名（「FX1」）</summary>
    public string Title => $"FX{_unit.Number}";

    /// <summary>3 つの枠</summary>
    public IReadOnlyList<FxSlotViewModel> Slots { get; }

    /// <summary>オンか</summary>
    public bool On
    {
        get => _unit.On;
        set
        {
            if (_unit.On != value)
            {
                _unit.On = value;
                OnPropertyChanged();
            }
        }
    }

    /// <summary>濃さ（0〜1）</summary>
    public double DryWet
    {
        get => _unit.DryWet;
        set
        {
            float before = _unit.DryWet;
            _unit.DryWet = (float)value;
            if (_unit.DryWet != before)
            {
                OnPropertyChanged();
            }
        }
    }

    /// <summary>拍の長さの添字</summary>
    public int BeatIndex
    {
        get => _unit.BeatIndex;
        set
        {
            int before = _unit.BeatIndex;
            _unit.BeatIndex = value;
            if (_unit.BeatIndex != before)
            {
                OnPropertyChanged();
                OnPropertyChanged(nameof(BeatText));
                BeatDownCommand.RaiseCanExecuteChanged();
                BeatUpCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>拍の長さの表示（例「1/2 拍」）</summary>
    public string BeatText => FxCatalog.BeatText(_unit.Beats) + " 拍";

    /// <summary>デッキ 1 にかけるか</summary>
    public bool IsDeck1Target => (_unit.Targets & FxTarget.Deck1) != 0;

    /// <summary>デッキ 2 にかけるか</summary>
    public bool IsDeck2Target => (_unit.Targets & FxTarget.Deck2) != 0;

    /// <summary>デッキ 3 にかけるか</summary>
    public bool IsDeck3Target => (_unit.Targets & FxTarget.Deck3) != 0;

    /// <summary>デッキ 4 にかけるか</summary>
    public bool IsDeck4Target => (_unit.Targets & FxTarget.Deck4) != 0;

    /// <summary>マスターにかけるか</summary>
    public bool IsMasterTarget => (_unit.Targets & FxTarget.Master) != 0;

    /// <summary>オン・オフ</summary>
    public RelayCommand ToggleOnCommand { get; }

    /// <summary>拍を短くする</summary>
    public RelayCommand BeatDownCommand { get; }

    /// <summary>拍を長くする</summary>
    public RelayCommand BeatUpCommand { get; }

    /// <summary>かける先を入れたり外したりする（引数は "1"〜"4"・"M"）</summary>
    public RelayCommand ToggleTargetCommand { get; }

    /// <summary>かける先の引数を読む。</summary>
    internal static bool TryParseTarget(object? parameter, out FxTarget target)
    {
        target = parameter switch
        {
            "1" => FxTarget.Deck1,
            "2" => FxTarget.Deck2,
            "3" => FxTarget.Deck3,
            "4" => FxTarget.Deck4,
            "M" => FxTarget.Master,
            _ => FxTarget.None,
        };
        return target != FxTarget.None;
    }

    private void RaiseTargets()
    {
        OnPropertyChanged(nameof(IsDeck1Target));
        OnPropertyChanged(nameof(IsDeck2Target));
        OnPropertyChanged(nameof(IsDeck3Target));
        OnPropertyChanged(nameof(IsDeck4Target));
        OnPropertyChanged(nameof(IsMasterTarget));
    }
}
