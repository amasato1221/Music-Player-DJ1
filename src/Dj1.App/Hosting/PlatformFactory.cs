using System.Diagnostics.CodeAnalysis;
using MusicSoftware.Audio.Platform;
using MusicSoftware.Core.Logging;

namespace Dj1.App.Hosting;

/// <summary>
/// OS ごとの部品（P1 のもの）を作る。Windows 用ビルドは Windows 用、それ以外（Mac 用ビルド）は Mac 用。
/// </summary>
internal static class PlatformFactory
{
    /// <summary>Mac で MP3・M4A などを読むときの一時的な WAV を置くフォルダ</summary>
    public static string MacTempFolder => Path.Combine(Path.GetTempPath(), "Music-Player-DJ1");

    /// <summary>作成する（装置はまだ開かない）。</summary>
    /// <param name="logger">ログ</param>
    [ExcludeFromCodeCoverage(Justification = "本物の装置を使う。各部品は P1 のテストで確かめている")]
    public static PlatformServices Create(IAppLogger logger)
    {
#if WINDOWS_PLATFORM
        return MusicSoftware.Platform.Windows.WindowsPlatform.Create(logger);
#else
        return MusicSoftware.Platform.Mac.MacPlatform.Create(logger, MacTempFolder);
#endif
    }
}
