using Dj1.Core.Settings;
using Dj1.Engine.Mixing;
using Dj1.Engine.Output;
using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Core.Settings;
using MusicSoftware.Core.ViewModels;
using Dj1.ViewModels.Library;

namespace Dj1.ViewModels;

/// <summary>装置の選択肢（設定画面の一覧の 1 行）。</summary>
/// <param name="Id">装置 ID（null は「既定の装置」または「なし」）</param>
/// <param name="Name">表示名</param>
public sealed record DeviceChoice(string? Id, string Name)
{
    /// <inheritdoc />
    public override string ToString() => Name;
}

/// <summary>設定画面の左のページ。</summary>
/// <param name="Name">ページ名</param>
/// <param name="IsAvailable">この版で使えるか（使えないページは「準備中」）</param>
public sealed record SettingsPage(string Name, bool IsAvailable)
{
    /// <summary>一覧に出す名前</summary>
    public string DisplayName => IsAvailable ? Name : $"{Name}（準備中）";
}

/// <summary>
/// 設定画面（W-02）の中身。「音声出力」と「ライブラリ」（LibraryFolders を入れたとき）のページが使える。
/// </summary>
public sealed class SettingsViewModel : ObservableObject
{
    /// <summary>マスターの「既定の装置」の表示名</summary>
    public const string DefaultDeviceName = "既定の装置";

    /// <summary>ヘッドホンの「なし」の表示名</summary>
    public const string NoneDeviceName = "なし";

    private readonly IReadOnlyList<AudioDeviceInfo> _devices;
    private readonly Action<AudioSettings, OutputTarget> _playTest;
    private DeviceChoice _selectedMaster;
    private DeviceChoice _selectedCue;
    private int _selectedBufferMs;
    private AudioOutputModeChoice _selectedMode;
    private string? _cueWarning;
    private SettingsPage _selectedPage = null!;
    private IReadOnlyList<SettingsPage>? _pages;

    /// <summary>作成する。</summary>
    /// <param name="current">今の音声出力の設定</param>
    /// <param name="devices">今ある出力装置</param>
    /// <param name="supportsExclusiveMode">低遅延（排他モード）を選べるか（Windows のみ）</param>
    /// <param name="playTest">テスト音を鳴らす処理（画面で選んでいる設定と、出す先を渡す）</param>
    public SettingsViewModel(AudioSettings current, IReadOnlyList<AudioDeviceInfo> devices, bool supportsExclusiveMode, Action<AudioSettings, OutputTarget> playTest)
    {
        ArgumentNullException.ThrowIfNull(current);
        _devices = devices ?? throw new ArgumentNullException(nameof(devices));
        _playTest = playTest ?? throw new ArgumentNullException(nameof(playTest));

        var deviceChoices = devices.Select(d => new DeviceChoice(d.Id, d.Name)).ToList();
        MasterChoices = [new DeviceChoice(null, DefaultDeviceName), .. deviceChoices];
        CueChoices = [new DeviceChoice(null, NoneDeviceName), .. deviceChoices];
        ModeChoices = supportsExclusiveMode
            ? AudioOutputModeChoice.Available(hasAsioDrivers: false)
            : [AudioOutputModeChoice.Find(AudioOutputMode.Shared)];

        _selectedMaster = Pick(MasterChoices, current.MasterDeviceId);
        _selectedCue = Pick(CueChoices, current.CueDeviceId);
        _selectedBufferMs = SettingsRules.BufferChoices.Contains(current.BufferMs) ? current.BufferMs : 10;
        _selectedMode = ModeChoices.FirstOrDefault(c => c.Value == current.OutputMode) ?? ModeChoices[0];

        TestMasterCommand = new RelayCommand(() => _playTest(BuildResult(), OutputTarget.Master));
        TestCueCommand = new RelayCommand(() => _playTest(BuildResult(), OutputTarget.Cue), () => CanTestCue);
        UpdateCueWarning();
    }

    /// <summary>ライブラリのページの中身（null ならライブラリのページは「準備中」）</summary>
    public LibraryFoldersViewModel? LibraryFolders { get; init; }

    /// <summary>左のページ一覧（基本設計書 W-02 の 6 ページ）</summary>
    public IReadOnlyList<SettingsPage> Pages => _pages ??=
    [
        new("音声出力", true),
        new("デッキ", false),
        new("解析", false),
        new("表示", false),
        new("ライブラリ", LibraryFolders is not null),
        new("更新", false),
    ];

    /// <summary>選んでいるページ（使えないページを選んだら「準備中」と出す）</summary>
    public SettingsPage SelectedPage
    {
        get => _selectedPage ?? Pages[0];
        set
        {
            if (SetProperty(ref _selectedPage, value ?? Pages[0]))
            {
                OnPropertyChanged(nameof(IsAudioPage));
                OnPropertyChanged(nameof(IsLibraryPage));
                OnPropertyChanged(nameof(IsPreparingPage));
            }
        }
    }

    /// <summary>音声出力のページを出すか</summary>
    public bool IsAudioPage => SelectedPage == Pages[0];

    /// <summary>ライブラリのページを出すか</summary>
    public bool IsLibraryPage => SelectedPage == Pages[4] && SelectedPage.IsAvailable;

    /// <summary>「準備中」を出すか</summary>
    public bool IsPreparingPage => !SelectedPage.IsAvailable;

    /// <summary>マスター出力の選択肢（先頭は「既定の装置」）</summary>
    public IReadOnlyList<DeviceChoice> MasterChoices { get; }

    /// <summary>ヘッドホン出力の選択肢（先頭は「なし」）</summary>
    public IReadOnlyList<DeviceChoice> CueChoices { get; }

    /// <summary>バッファの選択肢（ミリ秒）</summary>
    public IReadOnlyList<int> BufferChoices => SettingsRules.BufferChoices;

    /// <summary>出力の方式の選択肢</summary>
    public IReadOnlyList<AudioOutputModeChoice> ModeChoices { get; }

    /// <summary>方式を選べるか（選択肢が 2 つ以上あるとき）</summary>
    public bool CanChooseMode => ModeChoices.Count > 1;

    /// <summary>選んでいるマスター出力</summary>
    public DeviceChoice SelectedMaster
    {
        get => _selectedMaster;
        set
        {
            if (SetProperty(ref _selectedMaster, value ?? MasterChoices[0]))
            {
                UpdateCueWarning();
            }
        }
    }

    /// <summary>選んでいるヘッドホン出力</summary>
    public DeviceChoice SelectedCue
    {
        get => _selectedCue;
        set
        {
            if (SetProperty(ref _selectedCue, value ?? CueChoices[0]))
            {
                UpdateCueWarning();
            }
        }
    }

    /// <summary>選んでいるバッファ（ミリ秒）</summary>
    public int SelectedBufferMs
    {
        get => _selectedBufferMs;
        set => SetProperty(ref _selectedBufferMs, value);
    }

    /// <summary>選んでいる方式</summary>
    public AudioOutputModeChoice SelectedMode
    {
        get => _selectedMode;
        set => SetProperty(ref _selectedMode, value ?? ModeChoices[0]);
    }

    /// <summary>ヘッドホン出力の注意（問題がなければ null）</summary>
    public string? CueWarning
    {
        get => _cueWarning;
        private set
        {
            if (SetProperty(ref _cueWarning, value))
            {
                OnPropertyChanged(nameof(HasCueWarning));
                OnPropertyChanged(nameof(CanSave));
            }
        }
    }

    /// <summary>ヘッドホン出力の注意があるか</summary>
    public bool HasCueWarning => CueWarning is not null;

    /// <summary>保存できるか（ヘッドホン出力に問題があるときは保存できない）</summary>
    public bool CanSave => CueWarning is null;

    /// <summary>ヘッドホンでテスト音を鳴らせるか（ヘッドホン出力を選んでいて問題がないとき）</summary>
    public bool CanTestCue => SelectedCue.Id is not null && CueWarning is null;

    /// <summary>マスターでテスト音を鳴らす</summary>
    public RelayCommand TestMasterCommand { get; }

    /// <summary>ヘッドホンでテスト音を鳴らす</summary>
    public RelayCommand TestCueCommand { get; }

    /// <summary>画面で選んだ内容を設定にする。</summary>
    public AudioSettings BuildResult() => new()
    {
        MasterDeviceId = SelectedMaster.Id,
        CueDeviceId = SelectedCue.Id,
        BufferMs = SelectedBufferMs,
        OutputMode = SelectedMode.Value,
    };

    /// <summary>設定の装置 ID に合う選択肢を選ぶ（見つからなければ先頭）。</summary>
    private static DeviceChoice Pick(IReadOnlyList<DeviceChoice> choices, string? id) =>
        choices.FirstOrDefault(c => c.Id == id) ?? choices[0];

    private void UpdateCueWarning()
    {
        CueWarning = CueRoutingPolicy.Resolve(SelectedMaster.Id, SelectedCue.Id, _devices).Reason;
        OnPropertyChanged(nameof(CanTestCue));
        TestCueCommand.RaiseCanExecuteChanged();
    }
}
