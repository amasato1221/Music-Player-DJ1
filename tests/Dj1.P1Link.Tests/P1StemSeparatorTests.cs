using Dj1.Library.Tests;
using Dj1.P1Link.Stems;
using MusicSoftware.Audio.Separation;

namespace Dj1.P1Link.Tests;

/// <summary>P1 の共有部品でパートを作る（P1連携_テスト仕様書 3.8、T-D01〜D03）。</summary>
public sealed class P1StemSeparatorTests : IDisposable
{
    private readonly TempDir _dir = new();

    public void Dispose() => _dir.Dispose();

    [Fact]
    public void T_D01_モデルの有無とモデルの場所()
    {
        string models = Path.Combine(_dir.Path, "models");
        using var separator = new P1StemSeparator(P1Deps.Create(models));
        Assert.Equal(Path.Combine(models, StemModelInfo.FileName), separator.ModelPath);
        Assert.False(separator.IsModelInstalled);
        Directory.CreateDirectory(models);
        File.WriteAllText(separator.ModelPath, "m");
        Assert.True(separator.IsModelInstalled);
    }

    [Fact]
    public void T_D02_4パートを作りボーカルがあればボーカルも残す()
    {
        string song = _dir.File("song.wav");
        using (var writer = new NAudio.Wave.WaveFileWriter(song, NAudio.Wave.WaveFormat.CreateIeeeFloatWaveFormat(44100, 2)))
        {
            for (int i = 0; i < 22050; i++)
            {
                float v = 0.3f * MathF.Sin(i * 0.05f);
                writer.WriteSample(v);
                writer.WriteSample(v);
            }
        }

        using var separator = new P1StemSeparator(P1Deps.Create(Path.Combine(_dir.Path, "models")), OnnxComputeOptions.CpuOnly);
        var progress = new List<double>();
        string output = Path.Combine(_dir.Path, "stems", "t1");
        var files = separator.Separate(song, output, progress.Add, CancellationToken.None);
        Assert.Equal(StemKinds.All.Count, files.Count);
        Assert.All(files, f => Assert.True(File.Exists(f.Path)));
        Assert.NotEmpty(progress);
        Assert.Contains(files, f => f.Kind == StemKind.Vocals);
    }

    [Fact]
    public async Task T_D03_モデルの取得はP1の取得部品に任せる_失敗は例外のまま()
    {
        using var separator = new P1StemSeparator(P1Deps.Create(Path.Combine(_dir.Path, "models")));
        await Assert.ThrowsAsync<HttpRequestException>(() => separator.DownloadModelAsync(null, CancellationToken.None));
        Assert.False(separator.IsModelInstalled);
        Assert.Throws<ArgumentNullException>(() => new P1StemSeparator(null!));
    }
}
