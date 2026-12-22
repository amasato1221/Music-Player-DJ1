using Dj1.Engine.Recording;

namespace Dj1.Engine.Tests.Recording;

/// <summary>録音のファイルの名前・移動・破棄（録音 テスト仕様書 T-R61〜R70）。</summary>
public class RecordingFilesTests
{
    private static RecordingResult Rec(params string[] files) =>
        new(files, [.. files.Select(_ => TimeSpan.FromSeconds(1))], TimeSpan.FromSeconds(files.Length), 0, null);

    [Fact]
    public void T_R61_既定の保存先と名前()
    {
        Assert.Equal(Path.Combine("M", "DJ1 録音"), RecordingFiles.DefaultFolder("M"));
        var at = new DateTime(2026, 12, 21, 15, 4, 5);
        Assert.Equal("DJ1 録音 2026-12-21 15-04", RecordingFiles.DefaultName(at));
        Assert.Equal("録音中 20261221-150405", RecordingFiles.TemporaryName(at));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("  .. ", null)]
    [InlineData(" 夜の ミックス. ", "夜の ミックス")]
    [InlineData("a/b\\c:d*e?f\"g<h>i|j\tk", "a_b_c_d_e_f_g_h_i_j_k")]
    public void T_R62_名前を使える形にする(string? input, string? expected) =>
        Assert.Equal(expected, RecordingFiles.Sanitize(input));

    [Fact]
    public void T_R63_長すぎる名前は切る()
    {
        string name = new string('あ', 99) + " " + new string('い', 10);
        Assert.Equal(new string('あ', 99), RecordingFiles.Sanitize(name));
        Assert.Equal(100, RecordingFiles.Sanitize(new string('x', 150))!.Length);
    }

    [Fact]
    public void T_R64_名前を付けて移す_分かれたファイルも番号付き()
    {
        using var temp = new TempFolder();
        string a = Path.Combine(temp.Path, "録音中.wav");
        string b = Path.Combine(temp.Path, "録音中 (2).wav");
        File.WriteAllText(a, "1");
        File.WriteAllText(b, "2");
        string to = Path.Combine(temp.Path, "保存先");
        var moved = RecordingFiles.MoveTo(Rec(a, b), to, "夜");
        Assert.Equal([Path.Combine(to, "夜.wav"), Path.Combine(to, "夜 (2).wav")], moved.Files);
        Assert.Equal("2", File.ReadAllText(moved.Files[1]));
        Assert.False(File.Exists(a));
        Assert.Equal(TimeSpan.FromSeconds(2), moved.Duration);
    }

    [Fact]
    public void T_R65_同じ名前があれば番号を足す_wav_cue_txt_分割ファイルのどれでも()
    {
        var taken = new HashSet<string>
        {
            Path.Combine("d", "夜.wav"),
            Path.Combine("d", "夜 (2).cue"),
            Path.Combine("d", "夜 (3).txt"),
            Path.Combine("d", "夜 (4) (2).wav"),
        };
        Assert.Equal("夜 (5)", RecordingFiles.UniqueBaseName("d", "夜", 2, taken.Contains));
        Assert.Equal("夜 (4)", RecordingFiles.UniqueBaseName("d", "夜", 1, taken.Contains));
        Assert.Equal("夜 (4)", RecordingFiles.UniqueBaseName("d", "夜", 0, taken.Contains));
        Assert.Equal("朝", RecordingFiles.UniqueBaseName("d", "朝", 1, taken.Contains));
    }

    [Fact]
    public void T_R66_同じ場所なら移さない()
    {
        using var temp = new TempFolder();
        string a = Path.Combine(temp.Path, "夜.wav");
        File.WriteAllText(a, "1");
        var moved = RecordingFiles.MoveTo(Rec(a), temp.Path, "夜", _ => false);
        Assert.Equal([a], moved.Files);
        Assert.True(File.Exists(a));
    }

    [Fact]
    public void T_R67_移すときの引数の確認()
    {
        Assert.Throws<ArgumentNullException>(() => RecordingFiles.MoveTo(null!, "d", "n"));
        Assert.ThrowsAny<ArgumentException>(() => RecordingFiles.MoveTo(Rec(), " ", "n"));
        Assert.ThrowsAny<ArgumentException>(() => RecordingFiles.MoveTo(Rec(), "d", ""));
    }

    [Fact]
    public void T_R68_破棄は無いファイルを飛ばして消す()
    {
        using var temp = new TempFolder();
        string a = Path.Combine(temp.Path, "a.wav");
        File.WriteAllText(a, "1");
        RecordingFiles.Discard(Rec(a, Path.Combine(temp.Path, "none.wav")));
        Assert.False(File.Exists(a));
        Assert.Throws<ArgumentNullException>(() => RecordingFiles.Discard(null!));
    }
}
