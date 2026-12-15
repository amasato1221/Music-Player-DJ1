using System.Globalization;
using Dj1.Engine.Mixing;
using MusicSoftware.Core.ViewModels;

namespace Dj1.ViewModels;

/// <summary>
/// ミキサー欄と FX の帯の中身（F-31〜F-36）。チャンネル 4 本・クロスフェーダー・マスター音量・試聴の混ぜ具合・ヘッドホン音量・メーター、
/// エフェクト FX1・FX2、ワンタッチエフェクトの種類。
/// </summary>
public sealed class MixerViewModel : ObservableObject
{
    /// <summary>リミッターが動いていると見なす下げ幅（1 - 倍率。約 0.1dB）</summary>
    public const float LimitingThreshold = 0.0115f;

    private readonly DjMixer _mixer;
    private double _masterMeterLeft;
    private double _masterMeterRight;
    private bool _isLimiting;
    private bool _showKnobs = true;
    private double _shownBpm = double.NaN;

    /// <summary>作成する。</summary>
    /// <param name="mixer">エンジンのミキサー</param>
    public MixerViewModel(DjMixer mixer)
    {
        _mixer = mixer ?? throw new ArgumentNullException(nameof(mixer));
        Channels = mixer.Channels.Select(c => new MixerChannelViewModel(c, () => _mixer.ColorFx)).ToArray();
        Fx1 = new FxUnitViewModel(mixer.Fx1);
        Fx2 = new FxUnitViewModel(mixer.Fx2);
        CycleColorFxCommand = new RelayCommand(() => ColorFx = ColorFx switch
        {
            ColorFxType.Filter => ColorFxType.Echo,
            ColorFxType.Echo => ColorFxType.Noise,
            _ => ColorFxType.Filter,
        });
        SetCurveCommand = new RelayCommand(
            p =>
            {
                _ = TryParseCurve(p, out var curve);
                Curve = curve;
            },
            p => TryParseCurve(p, out _));
        CycleCurveCommand = new RelayCommand(() => Curve = Curve switch
        {
            CrossfaderCurve.Smooth => CrossfaderCurve.Standard,
            CrossfaderCurve.Standard => CrossfaderCurve.Sharp,
            _ => CrossfaderCurve.Smooth,
        });
    }

    /// <summary>チャンネル 1〜4（添字 0〜3）</summary>
    public IReadOnlyList<MixerChannelViewModel> Channels { get; }

    /// <summary>チャンネル 1</summary>
    public MixerChannelViewModel Channel1 => Channels[0];

    /// <summary>チャンネル 2</summary>
    public MixerChannelViewModel Channel2 => Channels[1];

    /// <summary>チャンネル 3</summary>
    public MixerChannelViewModel Channel3 => Channels[2];

    /// <summary>チャンネル 4</summary>
    public MixerChannelViewModel Channel4 => Channels[3];

    /// <summary>エフェクト FX1</summary>
    public FxUnitViewModel Fx1 { get; }

    /// <summary>エフェクト FX2</summary>
    public FxUnitViewModel Fx2 { get; }

    /// <summary>ワンタッチエフェクトの種類</summary>
    public ColorFxType ColorFx
    {
        get => _mixer.ColorFx;
        set
        {
            if (_mixer.ColorFx != value)
            {
                _mixer.ColorFx = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(ColorFxText));
                foreach (var channel in Channels)
                {
                    channel.RaiseColorChanged();
                }
            }
        }
    }

    /// <summary>ワンタッチエフェクトの表示名</summary>
    public string ColorFxText => MixerFormat.ColorName(ColorFx);

    /// <summary>ワンタッチエフェクトを フィルター → エコー → ノイズ → フィルター… の順に変える</summary>
    public RelayCommand CycleColorFxCommand { get; }

    /// <summary>エフェクトの拍に使うテンポの表示（例「BPM 120.0」）</summary>
    public string BpmText => "BPM " + _mixer.Bpm.ToString("0.0", CultureInfo.InvariantCulture);

    /// <summary>クロスフェーダー（-1 = A だけ〜+1 = B だけ）</summary>
    public double Crossfader
    {
        get => _mixer.Crossfader.Position;
        set => Set(value, v => _mixer.Crossfader.Position = v, () => _mixer.Crossfader.Position);
    }

    /// <summary>クロスフェーダーのカーブ</summary>
    public CrossfaderCurve Curve
    {
        get => _mixer.Crossfader.Curve;
        set
        {
            if (_mixer.Crossfader.Curve != value)
            {
                _mixer.Crossfader.Curve = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsSmoothCurve));
                OnPropertyChanged(nameof(IsStandardCurve));
                OnPropertyChanged(nameof(IsSharpCurve));
                OnPropertyChanged(nameof(CurveText));
            }
        }
    }

    /// <summary>なめらかか</summary>
    public bool IsSmoothCurve => Curve == CrossfaderCurve.Smooth;

    /// <summary>標準か</summary>
    public bool IsStandardCurve => Curve == CrossfaderCurve.Standard;

    /// <summary>急か</summary>
    public bool IsSharpCurve => Curve == CrossfaderCurve.Sharp;

    /// <summary>マスター音量（0〜1）</summary>
    public double MasterVolume
    {
        get => _mixer.MasterVolume;
        set => Set(value, v => _mixer.MasterVolume = v, () => _mixer.MasterVolume);
    }

    /// <summary>試聴とマスターの混ぜ具合（0 = 試聴だけ、1 = マスターだけ）</summary>
    public double CueMix
    {
        get => _mixer.CueMix;
        set => Set(value, v => _mixer.CueMix = v, () => _mixer.CueMix);
    }

    /// <summary>ヘッドホン音量（0〜1）</summary>
    public double HeadphoneVolume
    {
        get => _mixer.HeadphoneVolume;
        set => Set(value, v => _mixer.HeadphoneVolume = v, () => _mixer.HeadphoneVolume);
    }

    /// <summary>マスターのメーター 左（0〜1）</summary>
    public double MasterMeterLeft
    {
        get => _masterMeterLeft;
        private set => SetProperty(ref _masterMeterLeft, value);
    }

    /// <summary>マスターのメーター 右（0〜1）</summary>
    public double MasterMeterRight
    {
        get => _masterMeterRight;
        private set => SetProperty(ref _masterMeterRight, value);
    }

    /// <summary>リミッターが音を下げているか（音が大きすぎる知らせ）</summary>
    public bool IsLimiting
    {
        get => _isLimiting;
        private set => SetProperty(ref _isLimiting, value);
    }

    /// <summary>つまみ（ゲイン・EQ・フィルター）を出すか（ライブラリ大の並びでは隠してフェーダーだけにする）</summary>
    public bool ShowKnobs
    {
        get => _showKnobs;
        internal set => SetProperty(ref _showKnobs, value);
    }

    /// <summary>カーブの表示名</summary>
    public string CurveText => Curve switch
    {
        CrossfaderCurve.Smooth => "なめらか",
        CrossfaderCurve.Sharp => "急",
        _ => "標準",
    };

    /// <summary>クロスフェーダーのカーブを変える（引数は "Smooth" / "Standard" / "Sharp" か CrossfaderCurve）</summary>
    public RelayCommand SetCurveCommand { get; }

    /// <summary>カーブを なめらか → 標準 → 急 → なめらか… の順に変える</summary>
    public RelayCommand CycleCurveCommand { get; }

    /// <summary>メーターを今の値にする（画面が 60 回/秒で呼ぶ）。</summary>
    public void RefreshMeters()
    {
        foreach (var channel in Channels)
        {
            channel.RefreshMeter();
        }

        MasterMeterLeft = MixerFormat.NextMeter(MasterMeterLeft, _mixer.MasterMeterLeft.Take());
        MasterMeterRight = MixerFormat.NextMeter(MasterMeterRight, _mixer.MasterMeterRight.Take());
        IsLimiting = _mixer.LimiterReduction.Take() >= LimitingThreshold;
        if (_mixer.Bpm != _shownBpm)
        {
            _shownBpm = _mixer.Bpm;
            OnPropertyChanged(nameof(BpmText));
        }
    }

    /// <summary>
    /// 表示するデッキの数に合わせてチャンネルを隠す。
    /// </summary>
    /// <param name="deckCount">2 か 4</param>
    public void ApplyDeckCount(int deckCount)
    {
        foreach (var channel in Channels)
        {
            channel.IsVisible = channel.Number <= deckCount;
        }
    }

    /// <summary>カーブの引数を読む。</summary>
    internal static bool TryParseCurve(object? parameter, out CrossfaderCurve curve)
    {
        switch (parameter)
        {
            case CrossfaderCurve value when Enum.IsDefined(value):
                curve = value;
                return true;
            case string text when Enum.TryParse(text, ignoreCase: false, out CrossfaderCurve parsed) && Enum.IsDefined(parsed):
                curve = parsed;
                return true;
            default:
                curve = CrossfaderCurve.Standard;
                return false;
        }
    }

    private void Set(double value, Action<float> write, Func<float> read, [System.Runtime.CompilerServices.CallerMemberName] string? property = null)
    {
        float before = read();
        write((float)value);
        if (read() != before)
        {
            OnPropertyChanged(property);
        }
    }
}
