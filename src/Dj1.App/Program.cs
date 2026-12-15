using System.Diagnostics.CodeAnalysis;
using Avalonia;

namespace Dj1.App;

/// <summary>アプリの入口。</summary>
[ExcludeFromCodeCoverage(Justification = "起動の入口。組み立ては AppHost と MainWindow のテストで確かめる")]
public static class Program
{
    /// <summary>Avalonia のアプリを起動する。</summary>
    /// <param name="args">起動引数</param>
    [STAThread]
    public static void Main(string[] args) => BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);

    /// <summary>Avalonia のアプリの設定（デザイナーも使う）。</summary>
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .With(new MacOSPlatformOptions { DisableDefaultApplicationMenuItems = true })
            .LogToTrace();
}
