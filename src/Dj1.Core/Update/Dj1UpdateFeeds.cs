using System.Runtime.InteropServices;
using MusicSoftware.Core.Platform;
using MusicSoftware.Core.Update;

namespace Dj1.Core.Update;

/// <summary>
/// DJ1 の更新の探し先（Velopack のチャネル、基本設計書 8章）。
/// P1 と違い、Windows の開発者版は「win-dev」（P1 は「dev」）。Mac は P1 と同じ名前（Intel 用と Apple シリコン用で分ける）。
/// </summary>
public static class Dj1UpdateFeeds
{
    /// <summary>更新を取りに行くリポジトリ（公開リポジトリなのでトークンは使わない）</summary>
    public const string RepositoryUrl = "https://github.com/amasato1221/Music-Player-DJ1";

    /// <summary>Windows の安定版のチャネル名</summary>
    public const string WindowsStable = "win";

    /// <summary>Windows の開発者版のチャネル名</summary>
    public const string WindowsDeveloper = "win-dev";

    /// <summary>
    /// 系統と OS・CPU から探し先を決める。開発者版はプレリリースも探す。
    /// 定義にない系統は安定版として扱う（開発者版が意図せず届かないように）。
    /// </summary>
    /// <param name="channel">系統</param>
    /// <param name="os">動いている OS</param>
    /// <param name="architecture">アプリ（プロセス）の CPU の種類</param>
    public static UpdateFeed GetFeed(UpdateChannel channel, OsKind os, Architecture architecture)
    {
        if (os == OsKind.MacOS)
        {
            // Mac は P1 と同じ名前（osx-x64 / osx-x64-dev / osx-arm64 / osx-arm64-dev）
            return UpdateChannelPolicy.GetFeed(channel, os, architecture);
        }

        return channel == UpdateChannel.Developer
            ? new UpdateFeed(WindowsDeveloper, IncludePrerelease: true)
            : new UpdateFeed(WindowsStable, IncludePrerelease: false);
    }

    /// <summary>
    /// 画面のタイトル。開発者版（版数に「-」が付く）なら「（開発者版）」を付ける（P1 と同じ）。
    /// </summary>
    /// <param name="version">アプリの版数</param>
    public static string WindowTitle(string? version) =>
        UpdateChannelPolicy.IsPreviewVersion(version) ? "DJ1（開発者版）" : "DJ1";
}
