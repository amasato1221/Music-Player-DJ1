using System.Runtime.InteropServices;
using Dj1.Core.Update;
using MusicSoftware.Core.Platform;
using MusicSoftware.Core.Update;

namespace Dj1.Core.Tests;

/// <summary>更新の探し先とタイトル（テスト仕様書 T-C30〜C33）。</summary>
public class UpdateFeedsTests
{
    [Theory]
    [InlineData(UpdateChannel.Stable, OsKind.Windows, Architecture.X64, "win", false)]
    [InlineData(UpdateChannel.Developer, OsKind.Windows, Architecture.X64, "win-dev", true)]
    [InlineData(UpdateChannel.Stable, OsKind.MacOS, Architecture.X64, "osx-x64", false)]
    [InlineData(UpdateChannel.Developer, OsKind.MacOS, Architecture.X64, "osx-x64-dev", true)]
    [InlineData(UpdateChannel.Stable, OsKind.MacOS, Architecture.Arm64, "osx-arm64", false)]
    [InlineData(UpdateChannel.Developer, OsKind.MacOS, Architecture.Arm64, "osx-arm64-dev", true)]
    [InlineData((UpdateChannel)9, OsKind.Windows, Architecture.X64, "win", false)]
    [InlineData(UpdateChannel.Developer, OsKind.Other, Architecture.X64, "win-dev", true)]
    public void 系統とOSとCPUでチャネルを決める(UpdateChannel channel, OsKind os, Architecture arch, string expected, bool pre)
    {
        UpdateFeed feed = Dj1UpdateFeeds.GetFeed(channel, os, arch);
        Assert.Equal(expected, feed.VelopackChannel);
        Assert.Equal(pre, feed.IncludePrerelease);
    }

    [Theory]
    [InlineData("0.1.0", "DJ1")]
    [InlineData("0.1.0-beta.1", "DJ1（開発者版）")]
    [InlineData(null, "DJ1")]
    public void 開発者版ならタイトルに付ける(string? version, string expected) =>
        Assert.Equal(expected, Dj1UpdateFeeds.WindowTitle(version));

    [Fact]
    public void 更新はDJ1のリポジトリから取る() =>
        Assert.Equal("https://github.com/amasato1221/Music-Player-DJ1", Dj1UpdateFeeds.RepositoryUrl);
}
