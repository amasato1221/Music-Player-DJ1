using Dj1.Core.Settings;
using Dj1.Library;
using Dj1.ViewModels.Library;
using Dj1.Engine.Mixing;
using Dj1.Engine.Output;
using Dj1.ViewModels;
using MusicSoftware.Audio.Platform;
using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Settings;

namespace Dj1.App.Hosting;

/// <summary>
/// アプリの組み立て（設定・エンジン・出力・メイン画面の中身）。本物の装置と画面から切り離してあるので、偽物を使って確かめられる。
/// </summary>
public sealed class AppHost : IDisposable
{
    /// <summary>出力を開けなかったときの上部バーの表示</summary>
    public const string OutputFailedText = "開けませんでした（設定で装置を選び直してください）";

    private readonly ISettingsStore _store;
    private readonly IAppLogger _logger;
    private readonly TimeProvider _time;
    private readonly Func<SettingsViewModel, Task<bool>> _showSettings;
    private readonly Dj1SettingsService _settingsService;
    private readonly MusicLibrary? _library;
    private readonly ILibraryDialogs? _libraryDialogs;
    private readonly Func<Task<string?>>? _pickFolder;
    private readonly Action<Action> _post;
    private Dj1Settings _settings = new();

    /// <summary>作成する。</summary>
    /// <param name="masterDevice">マスター用の出力装置</param>
    /// <param name="cueDevice">ヘッドホン用の出力装置</param>
    /// <param name="store">設定ファイル</param>
    /// <param name="logger">ログ</param>
    /// <param name="time">時刻</param>
    /// <param name="showSettings">設定画面を出し、保存なら true を返す処理</param>
    /// <param name="library">ライブラリ（null ならライブラリの画面は出さない）</param>
    /// <param name="libraryDialogs">ライブラリの小さな窓</param>
    /// <param name="pickFolder">ライブラリのフォルダを選ぶ窓を出す処理</param>
    /// <param name="post">画面のスレッドで動かす処理（null ならその場で動かす）</param>
    public AppHost(
        IAudioOutputDevice masterDevice,
        IAudioOutputDevice cueDevice,
        ISettingsStore store,
        IAppLogger logger,
        TimeProvider time,
        Func<SettingsViewModel, Task<bool>> showSettings,
        MusicLibrary? library = null,
        ILibraryDialogs? libraryDialogs = null,
        Func<Task<string?>>? pickFolder = null,
        Action<Action>? post = null)
    {
        _library = library;
        _libraryDialogs = libraryDialogs;
        _pickFolder = pickFolder;
        _post = post ?? (a => a());
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _time = time ?? throw new ArgumentNullException(nameof(time));
        _showSettings = showSettings ?? throw new ArgumentNullException(nameof(showSettings));
        _settingsService = new Dj1SettingsService(_store);
        Engine = new DjEngine();
        Output = new DualOutput(masterDevice, cueDevice, Engine, logger);
    }

    /// <summary>DJ エンジン</summary>
    public DjEngine Engine { get; }

    /// <summary>出力（マスター・ヘッドホン）</summary>
    public DualOutput Output { get; }

    /// <summary>メイン画面の中身（Start の後に使える）</summary>
    public MainViewModel? Main { get; private set; }

    /// <summary>最後に始めたフォルダの取り込み（起動時・ライブラリのフォルダを変えたとき。なければ null）</summary>
    public Task? LibraryScan { get; private set; }

    /// <summary>
    /// 設定を読み、出力を開き、メイン画面の中身を作る。
    /// </summary>
    public MainViewModel Start()
    {
        _settings = _settingsService.Load();
        Main = new MainViewModel(_settings, _settingsService.Save, _time, Engine.Mixer);
        Main.SettingsRequested += async (_, _) => await OpenSettingsAsync();
        ApplyOutput(_settings.Audio);
        if (_library is not null && _libraryDialogs is not null)
        {
            Main.Library = new LibraryViewModel(_library, () => _settings.Library.Folders, _libraryDialogs, _post, _time);
            StartLibraryScan();
        }

        _logger.Info("起動しました");
        return Main;
    }

    /// <summary>
    /// 設定画面を出し、保存されたら出力を開き直す。キャンセルでテスト音のために変えた出力は元に戻す。
    /// </summary>
    /// <returns>保存されたら true</returns>
    public async Task<bool> OpenSettingsAsync()
    {
        var original = _settings.Audio;
        bool changedForTest = false;
        var vm = new SettingsViewModel(original, SafeDevices(), Output.SupportsExclusiveMode, (draft, target) =>
        {
            changedForTest = true;
            ApplyOutput(draft);
            Engine.PlayTestTone(target);
        })
        {
            LibraryFolders = Main!.Library is not null && _pickFolder is not null
                ? new LibraryFoldersViewModel(_settings.Library.Folders, _pickFolder)
                : null,
        };

        bool saved = await _showSettings(vm);
        if (saved)
        {
            _settings.Audio = vm.BuildResult();
            bool foldersChanged = false;
            if (vm.LibraryFolders is not null)
            {
                LibrarySettings library = vm.LibraryFolders.BuildResult();
                foldersChanged = !library.Folders.SequenceEqual(_settings.Library.Folders, StringComparer.OrdinalIgnoreCase);
                _settings.Library = library;
            }

            _settingsService.Save(_settings);
            ApplyOutput(_settings.Audio);
            if (foldersChanged)
            {
                StartLibraryScan();
            }
        }
        else if (changedForTest)
        {
            ApplyOutput(original);
        }

        return saved;
    }

    /// <inheritdoc />
    public void Dispose() => Output.Dispose();

    /// <summary>ライブラリのフォルダを裏で調べる（フォルダが未登録なら案内だけ）。失敗してもアプリは止めない。</summary>
    private void StartLibraryScan() => LibraryScan = ScanSafeAsync(Main!.Library!);

    private async Task ScanSafeAsync(LibraryViewModel library)
    {
        try
        {
            await library.RescanAsync();
        }
        catch (Exception ex)
        {
            _logger.Error("ライブラリのフォルダを調べられませんでした", ex);
        }
    }

    /// <summary>出力を開き、上部バーの表示を変える。開けなくてもアプリは止めない（詳細設計書 10章）。</summary>
    private void ApplyOutput(AudioSettings audio)
    {
        // 試聴の遅れの上限は出力のバッファ 4 回分（短すぎると途切れるため最低 60ms）
        Engine.Mixer.CueLatencyMs = Math.Max(DjMixer.DefaultCueLatencyMs, audio.BufferMs * 4);
        try
        {
            Output.Apply(audio);
            Main!.SetOutputStatus(Output.MasterDeviceName, Output.CueDeviceName);
        }
        catch (Exception ex)
        {
            _logger.Error("出力を開けませんでした", ex);
            Main!.SetOutputStatus(OutputFailedText, null);
        }
    }

    /// <summary>装置の一覧（取れなければ空）。</summary>
    private IReadOnlyList<MusicSoftware.Audio.Abstractions.AudioDeviceInfo> SafeDevices()
    {
        try
        {
            return Output.GetDevices();
        }
        catch (Exception ex)
        {
            _logger.Error("出力装置の一覧を取れませんでした", ex);
            return [];
        }
    }
}
