using Dj1.Analysis.Detection;
using Dj1.Analysis.Queue;
using Dj1.Analysis.Storage;
using Dj1.Core.Diagnostics;
using Dj1.Core.Help;
using Dj1.Core.Settings;
using Dj1.Library;
using Dj1.ViewModels.Library;
using Dj1.Engine.Decks;
using Dj1.Engine.Mixing;
using Dj1.Engine.Output;
using Dj1.ViewModels;
using Dj1.ViewModels.Analysis;
using MusicSoftware.Core.Diagnostics;
using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Update;

namespace Dj1.App.Hosting;

/// <summary>
/// アプリの組み立て（設定・エンジン・出力・メイン画面の中身・起動時の確認・自動更新）。
/// 本物の装置と画面から切り離してあるので、偽物を使って確かめられる。
/// </summary>
public sealed class AppHost : IDisposable
{
    /// <summary>出力を開けなかったときの上部バーの表示</summary>
    public const string OutputFailedText = "開けませんでした（設定で装置を選び直してください）";

    /// <summary>まだ更新を確認していないときのヘルプの表示</summary>
    public const string NotCheckedText = "まだ更新を確認していません";

    private readonly AppHostOptions _options;
    private readonly IAppLogger _logger;
    private readonly Dj1SettingsService _settingsService;
    private Dj1Settings _settings = new();
    private bool _updateScheduled;
    private bool _disposed;

    /// <summary>作成する。</summary>
    /// <param name="options">組み立てに使うもの</param>
    public AppHost(AppHostOptions options)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _logger = options.Logger;
        _settingsService = new Dj1SettingsService(options.Settings);
        Engine = options.TrackDecoder is null ? new DjEngine() : new DjEngine(options.TrackDecoder);
        Output = new DualOutput(options.MasterDevice, options.CueDevice, Engine, _logger);
        Updates = new UpdateCoordinator(options.CreateUpdateClient(() => _settings.General.UpdateChannel));
        Updates.StateChanged += (_, _) => _options.Post(OnUpdateStateChanged);
    }

    /// <summary>DJ エンジン</summary>
    public DjEngine Engine { get; }

    /// <summary>出力（マスター・ヘッドホン）</summary>
    public DualOutput Output { get; }

    /// <summary>自動更新の流れ</summary>
    public UpdateCoordinator Updates { get; }

    /// <summary>メイン画面の中身（Start の後に使える）</summary>
    public MainViewModel? Main { get; private set; }

    /// <summary>今の設定（Start の後に使える）</summary>
    public Dj1Settings Settings => _settings;

    /// <summary>最後に始めたフォルダの取り込み（起動時・ライブラリのフォルダを変えたとき。なければ null）</summary>
    public Task? LibraryScan { get; private set; }

    /// <summary>ライブラリと解析のつなぎ（ライブラリか解析の部品がなければ null）</summary>
    public LibraryAnalysisLink? Analysis { get; private set; }

    /// <summary>前回の異常終了の報告を裏で送っている処理（送っていなければ null。テストで終わるのを待つ）</summary>
    public Task? AbnormalExitReport { get; private set; }

    /// <summary>
    /// 設定を読み、出力を開き、メイン画面の中身を作る。
    /// </summary>
    public MainViewModel Start()
    {
        _settings = _settingsService.Load();
        Main = new MainViewModel(_settings, _settingsService.Save, _options.Time, Engine.Mixer, Engine.Decks);
        Main.SetAppVersion(_options.AppVersion);
        Main.SettingsRequested += async (_, _) => await OpenSettingsAsync();
        Main.HelpRequested += async (_, _) => await OpenHelpAsync();
        Main.RestartToUpdateRequested += (_, _) => RestartToUpdate();
        ApplyOutput(_settings.Audio);
        if (_options.Library is not null && _options.LibraryDialogs is not null)
        {
            Main.Library = new LibraryViewModel(_options.Library, () => _settings.Library.Folders, _options.LibraryDialogs, _options.Post, _options.Time);
            Main.Library.KeyNotation = _settings.Display.KeyNotation;
            foreach (var deck in Main.Decks)
            {
                // キュー点はライブラリの cues.json に保存する
                deck.CueStore = _options.Library.Cues;
                deck.Editor = Main.Library.Editor;
            }

            // 曲の情報の画面の「今の位置を 1 拍目に」: その曲を載せているデッキの位置
            var decks = Main.Decks;
            Main.Library.PlayheadOf = id => decks.FirstOrDefault(d => d.TrackId == id && d.HasTrack)?.Deck.PositionSeconds;

            StartAnalysis(Main.Library);
            StartLibraryScan();
        }

        _logger.Info($"起動しました（版 {_options.AppVersion}）");
        return Main;
    }

    /// <summary>
    /// メイン画面が出た後の確認（画面遷移図 2章）。利用上の注意 → 不具合の送信の同意 → 前回の異常終了 → 更新の確認の順。
    /// </summary>
    /// <returns>使い始めてよければ true。利用上の注意に同意しなかったら false（アプリを終了する）</returns>
    public async Task<bool> RunStartupAsync()
    {
        GeneralSettings general = _settings.General;
        if (Dj1Notices.NeedsAgreement(general.AcceptedNoticeVersion))
        {
            if (!await _options.Dialogs.ShowUsageNoticeAsync(new UsageNoticeViewModel()))
            {
                _logger.Info("利用上の注意に同意しなかったため終了します");
                _options.RequestShutdown();
                return false;
            }

            general.AcceptedNoticeVersion = Dj1Notices.Version;
            _settingsService.Save(_settings);
        }

        if (CrashReportPolicy.NeedsConsent(general.SendCrashReports))
        {
            general.SendCrashReports = await _options.Dialogs.AskAsync(Dj1Reporting.ConsentTitle, Dj1Reporting.ConsentMessage);
            _settingsService.Save(_settings);
        }

        await HandleAbnormalExitAsync();

        // 起動の邪魔をしないよう、更新の確認は待たない（失敗しても UpdateCoordinator が状態にするだけで例外は出ない）
        _ = CheckForUpdateAsync(manual: false);
        return true;
    }

    /// <summary>
    /// 更新を確認し、新しい版があれば裏でダウンロードする。
    /// </summary>
    /// <param name="manual">ヘルプから手で確認したなら true（自動確認がオフでも確認する）</param>
    public Task<UpdateState> CheckForUpdateAsync(bool manual) =>
        Updates.CheckAndDownloadAsync(manual, _settings.General.AutoCheckUpdates);

    /// <summary>
    /// 設定画面を出し、保存されたら出力を開き直す。キャンセルでテスト音のために変えた出力は元に戻す。
    /// </summary>
    /// <returns>保存されたら true</returns>
    public async Task<bool> OpenSettingsAsync()
    {
        var original = _settings.Audio;
        bool changedForTest = false;
        var vm = new SettingsViewModel(
            original,
            SafeDevices(),
            Output.SupportsExclusiveMode,
            (draft, target) =>
            {
                changedForTest = true;
                ApplyOutput(draft);
                Engine.PlayTestTone(target);
            },
            _settings.General,
            _options.AppVersion)
        {
            LibraryFolders = Main!.Library is not null && _options.PickLibraryFolder is not null
                ? new LibraryFoldersViewModel(_settings.Library.Folders, _options.PickLibraryFolder)
                : null,
            Analysis = Analysis is not null ? new AnalysisSettingsViewModel(_settings.Analysis, _settings.Display.KeyNotation) : null,
        };

        bool saved = await _options.Dialogs.ShowSettingsAsync(vm);
        if (saved)
        {
            UpdateChannel oldChannel = _settings.General.UpdateChannel;
            _settings.Audio = vm.BuildResult();
            _settings.General = vm.BuildGeneral();
            bool foldersChanged = false;
            if (vm.LibraryFolders is not null)
            {
                LibrarySettings library = vm.LibraryFolders.BuildResult();
                foldersChanged = !library.Folders.SequenceEqual(_settings.Library.Folders, StringComparer.OrdinalIgnoreCase);
                _settings.Library = library;
            }

            if (vm.Analysis is not null)
            {
                _settings.Analysis = vm.Analysis.BuildResult();
                _settings.Display.KeyNotation = vm.Analysis.SelectedNotation.Value;
                Analysis!.ApplySettings(_settings.Analysis);
                Main.Library!.KeyNotation = _settings.Display.KeyNotation;
                SetDeckKeyNotation();
                Analysis.RefreshDecks();
            }

            _settingsService.Save(_settings);
            ApplyOutput(_settings.Audio);
            if (foldersChanged)
            {
                StartLibraryScan();
            }

            if (_settings.General.UpdateChannel != oldChannel)
            {
                // 系統を変えたら、新しい系統で確かめ直す
                _ = CheckForUpdateAsync(manual: false);
            }
        }
        else if (changedForTest)
        {
            ApplyOutput(original);
        }

        return saved;
    }

    /// <summary>ヘルプ（バージョン情報・利用上の注意）を出す。</summary>
    public Task OpenHelpAsync()
    {
        var vm = new HelpViewModel(
            _options.AppVersion,
            _options.LogFolder,
            () => Updates.StatusText.Length > 0 ? Updates.StatusText : NotCheckedText,
            () => CheckForUpdateAsync(manual: true));
        return _options.Dialogs.ShowHelpAsync(vm);
    }

    /// <summary>
    /// 「再起動して更新」。終了の後で更新を適用して起動し直す（演奏中は押せない。基本設計書 8章）。
    /// </summary>
    /// <returns>終了を始めたら true</returns>
    public bool RestartToUpdate()
    {
        if (Main?.CanRestartToUpdate != true)
        {
            return false;
        }

        _updateScheduled = Updates.OnAppExit(restart: true);
        if (_updateScheduled)
        {
            _options.RequestShutdown();
        }

        return _updateScheduled;
    }

    /// <summary>終了の処理。ダウンロード済みの更新があれば終了の後で適用する（再起動はしない）。</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (!_updateScheduled)
        {
            Updates.OnAppExit(restart: false);
        }

        Analysis?.Dispose();
        _options.Library?.DeleteUnusedArtwork();
        Output.Dispose();
        _logger.Info("終了しました");
    }

    /// <summary>ライブラリのフォルダを裏で調べる（フォルダが未登録なら案内だけ）。失敗してもアプリは止めない。</summary>
    private void StartAnalysis(LibraryViewModel library)
    {
        if (_options.OpenForAnalysis is null || _options.AnalysisFolder is null)
        {
            return;
        }

        var store = new AnalysisStore(_options.AnalysisFolder);
        var queue = new AnalysisQueue(new TrackAnalyzer(_options.OpenForAnalysis), store, _logger);
        Analysis = new LibraryAnalysisLink(_options.Library!, queue, store, _options.Post);
        Analysis.ApplySettings(_settings.Analysis);
        Analysis.FailuresChanged += (_, _) => library.RefreshRows();
        library.IsAnalysisFailed = Analysis.IsFailed;
        library.ReanalyzeRequested += (_, track) => Analysis.Reanalyze(track);
        library.AnalyzedValuesOf = id => Analysis.LoadAnalyzed(id) is { } r ? new AnalyzedValues(r.Bpm, r.Grid?.FirstBeatSeconds, r.Key?.Name) : null;
        SetDeckKeyNotation();
        Analysis.AttachDecks(Main!.Decks);

        // デッキが鳴っている間は、設定によって解析を待つ
        Analysis.SetPlaying(Main.IsPerforming);
        Main.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.IsPerforming))
            {
                Analysis.SetPlaying(Main.IsPerforming);
            }
        };
        Analysis.Start();
    }

    /// <summary>デッキのキーの表記を設定に合わせる。</summary>
    private void SetDeckKeyNotation()
    {
        foreach (var deck in Main!.Decks)
        {
            deck.KeyNotation = _settings.Display.KeyNotation;
        }
    }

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

    /// <summary>
    /// 前回の異常終了を扱う。送信に同意していれば裏で送って上部バーで知らせ、同意していなければ設定へ案内する。
    /// </summary>
    private async Task HandleAbnormalExitAsync()
    {
        IReadOnlyList<RunMarker> exits = _options.PreviousAbnormalExits;
        bool? consented = _settings.General.SendCrashReports;
        switch (AbnormalExitPolicy.Decide(exits.Count, consented))
        {
            case AbnormalExitAction.Reported:
                var reporter = new TaggedProblemReporter(_options.Problems);
                AbnormalExitReport = _options.RunInBackground(() => AbnormalExitPolicy.Handle(
                    exits, consented, reporter, _options.ReadLog, _options.StartedLocal, _options.AppVersion));
                Main!.NoticeText = Dj1Reporting.ReportedStatus;
                break;
            case AbnormalExitAction.Guide:
                await _options.Dialogs.InformAsync(AbnormalExitPolicy.GuideTitle, Dj1Reporting.GuideMessage);
                break;
        }
    }

    private void OnUpdateStateChanged() => Main?.SetUpdateStatus(Updates.State, Updates.StatusText);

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
