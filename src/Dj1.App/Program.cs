using System.Diagnostics.CodeAnalysis;
using Avalonia;
using Velopack;

namespace Dj1.App;

/// <summary>アプリの入口。</summary>
[ExcludeFromCodeCoverage(Justification = "起動の入口。組み立ては AppHost と MainWindow のテストで確かめる")]
public static class Program
{
    /// <summary>
    /// 最初に Velopack の処理（インストール・更新・アンインストール時のフック）を実行し、その後に Avalonia のアプリを起動する。
    /// Velopack が処理を終えた場合はここで終了することがある（P1 と同じ）。
    /// </summary>
    /// <param name="args">起動引数</param>
    [STAThread]
    public static void Main(string[] args)
    {
        VelopackApp.Build().SetArgs(args).Run();
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    /// <summary>Avalonia のアプリの設定（デザイナーも使う）。</summary>
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .With(new MacOSPlatformOptions { DisableDefaultApplicationMenuItems = true })
            .LogToTrace();
}
