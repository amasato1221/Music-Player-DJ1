using Dj1.Engine.Mixing;
using MusicSoftware.Core.ViewModels;

namespace Dj1.ViewModels;

/// <summary>
/// ミキサーのチャンネル 1 本の画面の中身（F-31〜F-33）。つまみを動かすとすぐエンジンの <see cref="ChannelStrip"/> に書く。
/// </summary>
public sealed class MixerChannelViewModel : ObservableObject
{
    private readonly ChannelStrip _strip;
    private readonly Func<ColorFxType> _colorFx;
    private bool _isVisible = true;
    private double _meter;

    /// <summary>作成する（つまみの位置はエンジンの今の値から読む）。</summary>
    /// <param name="strip">エンジンのチャンネル</param>
    /// <param name="colorFx">今のワンタッチエフェクトの種類（省略時はフィルター）</param>
    public MixerChannelViewModel(ChannelStrip strip, Func<ColorFxType>? colorFx = null)
    {
        _strip = strip ?? throw new ArgumentNullException(nameof(strip));
        _colorFx = colorFx ?? (() => ColorFxType.Filter);
        ToggleCueCommand = new RelayCommand(() => CueOn = !CueOn);
        SetSideCommand = new RelayCommand(
            p =>
            {
                _ = TryParseSide(p, out var side);
                Side = side;
            },
            p => TryParseSide(p, out _));
        CycleSideCommand = new RelayCommand(() => Side = Side switch
        {
            CrossfaderSide.A => CrossfaderSide.Thru,
            CrossfaderSide.Thru => CrossfaderSide.B,
            _ => CrossfaderSide.A,
        });
    }

    /// <summary>チャンネル番号（1〜4）</summary>
    public int Number => _strip.Number;

    /// <summary>読み上げソフト用の名前</summary>
    public string AccessibleName => $"チャンネル {Number}";

    /// <summary>表示するか（2 デッキ表示ではチャンネル 3・4 を隠す）</summary>
    public bool IsVisible
    {
        get => _isVisible;
        internal set => SetProperty(ref _isVisible, value);
    }

    /// <summary>ゲイン（0〜1、中央 0dB）</summary>
    public double Gain
    {
        get => _strip.GainKnob;
        set => Set(value, v => _strip.GainKnob = v, () => _strip.GainKnob, nameof(GainText));
    }

    /// <summary>ゲインの表示</summary>
    public string GainText => MixerFormat.Db(MixerCurves.KnobToDb(_strip.GainKnob, MixerCurves.GainMaxDb));

    /// <summary>EQ 高域（0〜1、中央 0dB）</summary>
    public double High
    {
        get => _strip.HighKnob;
        set => Set(value, v => _strip.HighKnob = v, () => _strip.HighKnob, nameof(HighText));
    }

    /// <summary>EQ 高域の表示</summary>
    public string HighText => MixerFormat.Eq(_strip.HighKnob);

    /// <summary>EQ 中域</summary>
    public double Mid
    {
        get => _strip.MidKnob;
        set => Set(value, v => _strip.MidKnob = v, () => _strip.MidKnob, nameof(MidText));
    }

    /// <summary>EQ 中域の表示</summary>
    public string MidText => MixerFormat.Eq(_strip.MidKnob);

    /// <summary>EQ 低域</summary>
    public double Low
    {
        get => _strip.LowKnob;
        set => Set(value, v => _strip.LowKnob = v, () => _strip.LowKnob, nameof(LowText));
    }

    /// <summary>EQ 低域の表示</summary>
    public string LowText => MixerFormat.Eq(_strip.LowKnob);

    /// <summary>フィルター（-1〜+1、中央で素通し）</summary>
    public double Filter
    {
        get => _strip.Filter;
        set => Set(value, v => _strip.Filter = v, () => _strip.Filter, nameof(FilterText));
    }

    /// <summary>フィルター（ワンタッチエフェクト）の表示</summary>
    public string FilterText => MixerFormat.Color(_colorFx(), _strip.Filter);

    /// <summary>フィルターのつまみの名前（ワンタッチエフェクトの種類）</summary>
    public string FilterLabel => MixerFormat.ColorName(_colorFx());

    /// <summary>ワンタッチエフェクトの種類が変わったことを知らせる。</summary>
    internal void RaiseColorChanged()
    {
        OnPropertyChanged(nameof(FilterText));
        OnPropertyChanged(nameof(FilterLabel));
    }

    /// <summary>音量フェーダー（0〜1）</summary>
    public double Volume
    {
        get => _strip.Volume;
        set => Set(value, v => _strip.Volume = v, () => _strip.Volume, null);
    }

    /// <summary>試聴（ヘッドホンへ送る）</summary>
    public bool CueOn
    {
        get => _strip.CueOn;
        set
        {
            if (_strip.CueOn != value)
            {
                _strip.CueOn = value;
                OnPropertyChanged();
            }
        }
    }

    /// <summary>クロスフェーダーの割り当て</summary>
    public CrossfaderSide Side
    {
        get => _strip.Side;
        set
        {
            if (_strip.Side != value)
            {
                _strip.Side = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsSideA));
                OnPropertyChanged(nameof(IsSideThru));
                OnPropertyChanged(nameof(IsSideB));
                OnPropertyChanged(nameof(SideText));
            }
        }
    }

    /// <summary>割り当ての表示（「A」「THRU」「B」）</summary>
    public string SideText => Side switch
    {
        CrossfaderSide.A => "A",
        CrossfaderSide.B => "B",
        _ => "THRU",
    };

    /// <summary>A に割り当て中か</summary>
    public bool IsSideA => Side == CrossfaderSide.A;

    /// <summary>割り当てなしか</summary>
    public bool IsSideThru => Side == CrossfaderSide.Thru;

    /// <summary>B に割り当て中か</summary>
    public bool IsSideB => Side == CrossfaderSide.B;

    /// <summary>メーター（0〜1）</summary>
    public double Meter
    {
        get => _meter;
        private set => SetProperty(ref _meter, value);
    }

    /// <summary>試聴の入・切</summary>
    public RelayCommand ToggleCueCommand { get; }

    /// <summary>クロスフェーダーの割り当てを変える（引数は "A" / "Thru" / "B" か CrossfaderSide）</summary>
    public RelayCommand SetSideCommand { get; }

    /// <summary>割り当てを A → THRU → B → A… の順に変える</summary>
    public RelayCommand CycleSideCommand { get; }

    /// <summary>メーターを今の値にする（画面が 60 回/秒で呼ぶ）。</summary>
    public void RefreshMeter() => Meter = MixerFormat.NextMeter(Meter, _strip.Meter.Take());

    /// <summary>割り当ての引数を読む。</summary>
    internal static bool TryParseSide(object? parameter, out CrossfaderSide side)
    {
        switch (parameter)
        {
            case CrossfaderSide value when Enum.IsDefined(value):
                side = value;
                return true;
            case string text when Enum.TryParse(text, ignoreCase: false, out CrossfaderSide parsed) && Enum.IsDefined(parsed):
                side = parsed;
                return true;
            default:
                side = CrossfaderSide.Thru;
                return false;
        }
    }

    /// <summary>エンジンに書き、変わったときだけ知らせる（範囲外は エンジン側で端に寄せる）。</summary>
    private void Set(double value, Action<float> write, Func<float> read, string? textProperty, [System.Runtime.CompilerServices.CallerMemberName] string? property = null)
    {
        float before = read();
        write((float)value);
        if (read() != before)
        {
            OnPropertyChanged(property);
            if (textProperty is not null)
            {
                OnPropertyChanged(textProperty);
            }
        }
    }
}
