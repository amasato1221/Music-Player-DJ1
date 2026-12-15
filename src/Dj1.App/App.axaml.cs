using System.Diagnostics.CodeAnalysis;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Dj1.App.Dialogs;
using Dj1.App.Hosting;
using Dj1.App.Views;
using Dj1.Core.Logging;
using Dj1.Core.Platform;
using Dj1.Library;
using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Settings;

namespace Dj1.App;

/// <summary>アプリ本体（本物の装置・ファイルを組み立てる）。</summary>
[ExcludeFromCodeCoverage(Justification = "本物の装置とファイルを使う組み立て。中身は AppHost のテストで確かめる")]
public sealed class App : Application
{
    private AppHost? _host;

    /// <inheritdoc />
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    /// <inheritdoc />
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var paths = Dj1Paths.Current;
            IAppLogger logger = new TaggedLogger(new FileLogger(paths.Logs));
            var store = new JsonSettingsStore(paths.SettingsFile, logger);

            // マスター用とヘッドホン用に、OS の出力部品を 2 つ作る
            var master = PlatformFactory.Create(logger);
            var cue = PlatformFactory.Create(logger);
            var window = new MainWindow();
            var library = new MusicLibrary(paths.Library, logger);
            var dialogs = new LibraryDialogs(window);
            _host = new AppHost(
                master.AudioOutput,
                cue.AudioOutput,
                store,
                logger,
                TimeProvider.System,
                vm => SettingsWindow.ShowAsync(window, vm),
                library,
                dialogs,
                dialogs.PickFolderAsync,
                action => Dispatcher.UIThread.Post(action));
            window.DataContext = _host.Start();
            desktop.MainWindow = window;
            desktop.ShutdownRequested += (_, _) => _host.Dispose();
        }

        base.OnFrameworkInitializationCompleted();
    }
}
