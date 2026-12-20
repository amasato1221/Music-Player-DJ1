using Avalonia;
using Avalonia.Headless;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Styling;
using Avalonia.Threading;

// Avalonia の画面のスレッドはテスト全体で一つなので、テストクラスを並行して動かさない（P1 と同じ）
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Dj1.App.Tests;

/// <summary>テスト用のアプリ（アプリと同じ配色を読み込む）。</summary>
public sealed class TestApp : Application
{
    /// <inheritdoc />
    public override void Initialize()
    {
        RequestedThemeVariant = ThemeVariant.Dark;
        Styles.Add(new StyleInclude(new Uri("avares://Dj1.App.Tests/"))
        {
            Source = new Uri("avares://MusicSoftware.Shared.Avalonia/Theme/DarkTheme.axaml"),
        });
        Styles.Add(new StyleInclude(new Uri("avares://Dj1.App.Tests/"))
        {
            Source = new Uri("avares://Dj1/Views/Dj1Styles.axaml"),
        });
    }

    /// <summary>ヘッドレスで、Skia で実際に描く設定にする。</summary>
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<TestApp>()
            .UseSkia()
            .WithInterFont()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

/// <summary>画面のスレッドでテストを動かす。</summary>
public static class Ui
{
    private static readonly HeadlessUnitTestSession Session = HeadlessUnitTestSession.StartNew(typeof(TestApp));

    /// <summary>画面のスレッドで実行して終わるまで待つ。</summary>
    public static void Run(Action action) => Session.Dispatch(action, CancellationToken.None).GetAwaiter().GetResult();

    /// <summary>画面のスレッドで非同期の処理を実行して終わるまで待つ。</summary>
    public static void RunAsync(Func<Task> action) => Session.Dispatch(
        async () =>
        {
            // Func<Task> のままだと Dispatch<Task> が選ばれて中の処理の終わりを待たないので、結果のある形にして最後まで待つ
            await action();
            return true;
        },
        CancellationToken.None).GetAwaiter().GetResult();

    /// <summary>たまった画面の処理を進める。</summary>
    public static void Flush() => Dispatcher.UIThread.RunJobs();
}
