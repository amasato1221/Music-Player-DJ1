using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Dj1.App.Diagnostics;
using Dj1.App.Dialogs;
using Dj1.App.Hosting;
using Dj1.App.Update;
using Dj1.App.Views;
using Dj1.Core.Logging;
using Dj1.Core.Platform;
using Dj1.Analysis.Detection;
using Dj1.Library;
using Dj1.Engine.Decks;
using Dj1.P1Link.Stems;
using MusicSoftware.Audio.Separation;
using MusicSoftware.Core.Diagnostics;
using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Settings;
using MusicSoftware.Core.Util;
using MusicSoftware.Shared.Avalonia.Services;

namespace Dj1.App;

/// <summary>アプリ本体（本物の装置・ファイル・Sentry・Velopack を組み立てる）。</summary>
[ExcludeFromCodeCoverage(Justification = "本物の装置・ファイル・Sentry・Velopack を使う組み立て。中身は AppHost のテストで確かめる")]
public sealed class App : Application
{
    private IAppLogger _logger = NullLogger.Instance;
    private AppHost? _host;
    private RunMarkerStore? _runMarker;
    private Dj1CrashReporter? _crashReporter;

    /// <summary>アプリの版数（"0.1.0" など）</summary>
    public static string AppVersion
    {
        get
        {
            Assembly assembly = typeof(App).Assembly;
            string? info = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            return VersionFormatter.Format(info, assembly.GetName().Version);
        }
    }

    /// <inheritdoc />
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    /// <inheritdoc />
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            Startup(desktop);
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void Startup(IClassicDesktopStyleApplicationLifetime desktop)
    {
        var paths = Dj1Paths.Current;

        // 前回の起動のログと分けるため、ログを書き始める前の時刻を今回の起動の時刻とする
        DateTime startedLocal = DateTime.Now;
        _logger = new TaggedLogger(new FileLogger(paths.Logs));

        // 実行中の印を書き、前回の印が残っていれば異常終了として覚えておく（知らせるのは同意の確認の後。P1 と同じ）
        _runMarker = new RunMarkerStore(Path.Combine(paths.LocalData, "run"), _logger);
        IReadOnlyList<RunMarker> previousExits = _runMarker.Begin(Environment.ProcessId, ProcessLiveness.CurrentStartUtc(), AppVersion);
        _runMarker.SetMode("dj1");

        Dispatcher.UIThread.UnhandledException += OnUnhandledException;
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            _logger.Error("裏の処理で想定外のエラーが発生しました", args.Exception);
            args.SetObserved();
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            _logger.Error("想定外のエラーでアプリが終了します", args.ExceptionObject as Exception);

        var store = new JsonSettingsStore(paths.SettingsFile, _logger);
        string ReadToday() => LogFiles.ReadShared(LogFiles.PathFor(paths.Logs, DateOnly.FromDateTime(DateTime.Now))) ?? string.Empty;

        // 不具合の送信。同意は設定画面で変わるので、送るたびにそのときの値を見る
        _crashReporter = new Dj1CrashReporter(AppVersion, () => _host?.Settings.General.SendCrashReports, ReadToday, _logger);

        // マスター用とヘッドホン用に、OS の出力部品を 2 つ作る
        var master = PlatformFactory.Create(_logger);
        var cue = PlatformFactory.Create(_logger);
        var window = new MainWindow();
        var libraryDialogs = new LibraryDialogs(window);
        _host = new AppHost(new AppHostOptions
        {
            MasterDevice = master.AudioOutput,
            TrackDecoder = new PlatformTrackDecoder(master.AudioFiles),
            CueDevice = cue.AudioOutput,
            Settings = store,
            Logger = _logger,
            Dialogs = new AvaloniaAppDialogs(window),
            CreateUpdateClient = channel => new VelopackUpdateClient(_logger, channel),
            RequestShutdown = () => desktop.Shutdown(),
            Problems = _crashReporter,
            PreviousAbnormalExits = previousExits,
            ReadLog = date => LogFiles.ReadShared(LogFiles.PathFor(paths.Logs, date)),
            StartedLocal = startedLocal,
            AppVersion = AppVersion,
            LogFolder = paths.Logs,
            Post = AvaloniaUiDispatcher.UIThread.Post,
            Library = new MusicLibrary(paths.Library, _logger),
            LibraryDialogs = libraryDialogs,
            PickLibraryFolder = libraryDialogs.PickFolderAsync,
            OpenForAnalysis = path => new WaveStreamAudioDecoder(master.AudioFiles.OpenForPlayback(path)),
            AnalysisFolder = paths.Analysis,
            P1Paths = MusicSoftware.Core.Platform.AppPaths.Current,
            StemsFolder = paths.Stems,
            ModelFolder = Path.Combine(paths.LocalData, "models"),
            CreateStemSeparator = modelFolder => new P1StemSeparator(new StemSeparationDependencies
            {
                OpenDecoder = path => new WaveStreamAudioDecoder(master.AudioFiles.OpenForPlayback(path)),
                ModelFolder = modelFolder,
                DefaultSaveFolder = paths.Stems,
            }),
            P1ImportDialogs = libraryDialogs,
            RecordingFolder = Dj1.Engine.Recording.RecordingFiles.DefaultFolder(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic)),
            PickRecordingFolder = () => libraryDialogs.PickFolderAsync("録音の保存先を選ぶ"),
            P1Launcher = new Dj1.P1Link.Locating.P1Launcher(
                OperatingSystem.IsWindows(),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                StartProcess),
            P1PlaylistFolder = Path.Combine(paths.LocalData, "p1-playlists"),
            OpenFile = path => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true })?.Dispose(),
        });
        window.DataContext = _host.Start();
        window.Opened += async (_, _) => await _host.RunStartupAsync();
        desktop.MainWindow = window;
        desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;
        desktop.Exit += (_, _) => OnExit();
    }

    /// <summary>P1 を起動する（シェルを通さず、引数は 1 つずつ渡す）。</summary>
    private static void StartProcess(string executable, IReadOnlyList<string> arguments)
    {
        var info = new System.Diagnostics.ProcessStartInfo(executable) { UseShellExecute = false };
        foreach (string argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        System.Diagnostics.Process.Start(info)?.Dispose();
    }

    private void OnExit()
    {
        _host?.Dispose();
        _runMarker?.EndCleanly();   // 正常に終了したので実行中の印を消す
        _crashReporter?.Dispose();
    }

    private void OnUnhandledException(object? sender, DispatcherUnhandledExceptionEventArgs e)
    {
        // 演奏中は音を止めないよう、知らせて続ける（詳細設計書 10章）
        _logger.Error("想定外のエラーが発生しました", e.Exception);
        _crashReporter?.Capture(e.Exception);
        _ = MessageWindow.ShowAsync(
            (ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow,
            "エラー",
            $"想定外のエラーが発生しました。\n\n{e.Exception.Message}\n\n詳しい内容はログに記録しました。\n{Dj1Paths.Current.Logs}",
            MessageKind.Error);
        e.Handled = true;
    }
}
