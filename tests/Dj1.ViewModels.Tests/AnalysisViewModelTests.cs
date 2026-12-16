using Dj1.Core.Settings;
using Dj1.Library;
using Dj1.Library.Models;
using Dj1.Library.Scanning;
using Dj1.Tests.Shared;
using Dj1.ViewModels.Analysis;
using Dj1.ViewModels.Library;
using MusicSoftware.Audio.Abstractions;

namespace Dj1.ViewModels.Tests;

/// <summary>
/// 解析の画面まわり（設定画面の「解析」のページ・一覧の BPM/キーの表示・右クリックの「解析し直す」）のテスト。
/// テスト仕様書 解析_テスト仕様書.md 4章 T-A70〜。
/// </summary>
public sealed class AnalysisViewModelTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dj1-anvm-" + Guid.NewGuid().ToString("N"));
    private readonly FixedTime _time = new(new DateTimeOffset(2026, 12, 16, 12, 0, 0, TimeSpan.FromHours(9)));
    private readonly MusicLibrary _lib;

    public AnalysisViewModelTests()
    {
        Directory.CreateDirectory(_dir);
        _lib = new MusicLibrary(Path.Combine(_dir, "library"), new ListLogger(), new NameTagReader(), _time);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private LibraryTrack Add(string title, double? bpm = null, string? key = null)
    {
        string p = Path.Combine(_dir, "m", title + ".mp3");
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllText(p, "x");
        var t = _lib.Tracks.Add(p, new TrackTags(title, "", "", "", 61), TrackSources.Local);
        _lib.Tracks.SetAnalysis(t.Id, bpm, key);
        return _lib.Tracks.All.Single(x => x.Id == t.Id);
    }

    private static TrackRowViewModel Row(LibraryTrack t, KeyNotation notation, bool failed)
        => new(t, null, TimeZoneInfo.Utc) { KeyNotation = notation, AnalysisFailed = failed };

    // ---- 設定画面の「解析」のページ ----

    [Fact]
    public void T_A70_決まった範囲ならその選択肢を選ぶ()
    {
        var vm = new AnalysisSettingsViewModel(new AnalysisSettings { BpmMin = 88, BpmMax = 175, WhilePlaying = false }, KeyNotation.Circle);

        Assert.Same(AnalysisSettingsViewModel.Presets, vm.RangeChoices);
        Assert.Equal("88〜175", vm.SelectedRange.Name);
        Assert.False(vm.WhilePlaying);
        Assert.Equal(KeyNotation.Circle, vm.SelectedNotation.Value);
        Assert.Equal("70〜180（標準）", AnalysisSettingsViewModel.Presets[0].ToString());
        Assert.Equal("五度圏の番号（8短）", AnalysisSettingsViewModel.NotationChoices[1].ToString());
    }

    [Theory]
    [InlineData(70, 150)]   // 下限だけ一致
    [InlineData(60, 180)]   // 上限だけ一致
    [InlineData(60, 150)]   // どちらも違う
    public void T_A71_手で書いた範囲は選択肢に足して選ぶ(int min, int max)
    {
        var vm = new AnalysisSettingsViewModel(new AnalysisSettings { BpmMin = min, BpmMax = max }, (KeyNotation)99);

        Assert.Equal(AnalysisSettingsViewModel.Presets.Count + 1, vm.RangeChoices.Count);
        Assert.Equal($"{min}〜{max}", vm.SelectedRange.Name);
        Assert.Same(AnalysisSettingsViewModel.NotationChoices[0], vm.SelectedNotation);   // 知らない表記は音名
    }

    [Fact]
    public void T_A72_選び直して結果を作る_nullは先頭()
    {
        Assert.Throws<ArgumentNullException>(() => new AnalysisSettingsViewModel(null!, KeyNotation.Name));
        var vm = new AnalysisSettingsViewModel(new AnalysisSettings(), KeyNotation.Name);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.SelectedRange = vm.RangeChoices[4];
        vm.WhilePlaying = false;
        vm.SelectedNotation = AnalysisSettingsViewModel.NotationChoices[1];
        AnalysisSettings r = vm.BuildResult();

        Assert.Equal((98, 195, false), (r.BpmMin, r.BpmMax, r.WhilePlaying));
        Assert.Equal([nameof(vm.SelectedRange), nameof(vm.WhilePlaying), nameof(vm.SelectedNotation)], changed);

        vm.SelectedRange = null!;
        vm.SelectedNotation = null!;
        Assert.Same(vm.RangeChoices[0], vm.SelectedRange);
        Assert.Same(AnalysisSettingsViewModel.NotationChoices[0], vm.SelectedNotation);
    }

    private static SettingsViewModel Settings(AnalysisSettingsViewModel? analysis) =>
        new(new AudioSettings(), Array.Empty<AudioDeviceInfo>(), false, (_, _) => { }) { Analysis = analysis };

    // 判定: 解析のページを選んでいる && そのページが使える
    [Theory]
    [InlineData(2, true, true, false)]     // 選んでいる && 使える
    [InlineData(2, false, false, true)]    // 選んでいる && 準備中
    [InlineData(0, true, false, false)]    // 選んでいない && 使える
    [InlineData(1, false, false, true)]    // 選んでいない && 準備中
    public void T_A73_解析のページは中身を入れたときだけ出す(int page, bool hasAnalysis, bool analysisPage, bool preparing)
    {
        var vm = Settings(hasAnalysis ? new AnalysisSettingsViewModel(new AnalysisSettings(), KeyNotation.Name) : null);
        Assert.Equal(hasAnalysis ? "解析" : "解析（準備中）", vm.Pages[SettingsViewModel.AnalysisPageIndex].DisplayName);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.SelectedPageIndex = page;

        Assert.Equal((analysisPage, preparing), (vm.IsAnalysisPage, vm.IsPreparingPage));
        if (page != 0)
        {
            Assert.Contains(nameof(vm.IsAnalysisPage), changed);
        }
    }

    // ---- 一覧の BPM・キー ----

    // 判定: BPM あり / なし × 失敗 / 失敗でない
    [Theory]
    [InlineData(127.96, false, "128.0")]
    [InlineData(127.96, true, "128.0")]    // 値があれば失敗の印より値
    [InlineData(null, true, "—")]
    [InlineData(null, false, "")]
    public void T_A74_BPMの表示(double? bpm, bool failed, string expected)
    {
        Assert.Equal(expected, Row(Add("a", bpm), KeyNotation.Name, failed).BpmText);
    }

    // 判定: キーあり（読める / 読めない）/ なし × 失敗 × 表記
    [Theory]
    [InlineData("Am", KeyNotation.Name, false, "Am")]
    [InlineData("Am", KeyNotation.Circle, false, "8短")]
    [InlineData("Am", KeyNotation.Circle, true, "8短")]
    [InlineData("ふしぎ", KeyNotation.Circle, false, "ふしぎ")]   // 読めない文字はそのまま
    [InlineData(null, KeyNotation.Circle, true, "—")]
    [InlineData(null, KeyNotation.Name, false, "")]
    public void T_A75_キーの表示(string? key, KeyNotation notation, bool failed, string expected)
    {
        Assert.Equal(expected, Row(Add("a", key: key), notation, failed).KeyText);
    }

    [Fact]
    public void T_A76_一覧は表記と失敗の印を行に渡し_変えると作り直す()
    {
        var a = Add("a", 120, "C");
        var b = Add("b");
        var vm = new LibraryViewModel(_lib, () => [], new FakeDialogs(), x => x(), _time);
        Assert.Equal(KeyNotation.Name, vm.KeyNotation);
        Assert.Equal(["C", ""], vm.Rows.OrderBy(r => r.Title).Select(r => r.KeyText));

        vm.KeyNotation = KeyNotation.Circle;
        Assert.Equal("8長", vm.Rows.Single(r => r.Id == a.Id).KeyText);
        var before = vm.Rows.ToList();
        vm.KeyNotation = KeyNotation.Circle;   // 同じ値なら作り直さない
        Assert.Equal(before, vm.Rows);

        vm.IsAnalysisFailed = id => id == b.Id;
        Assert.Equal("—", vm.Rows.Single(r => r.Id == b.Id).BpmText);
        Assert.Same(vm.IsAnalysisFailed, vm.IsAnalysisFailed);
        Assert.Throws<ArgumentNullException>(() => vm.IsAnalysisFailed = null!);
    }

    [Fact]
    public void T_A77_解析し直す_選んでいない曲と見つからない曲はできない()
    {
        var a = Add("a");
        var b = Add("b");
        _lib.Tracks.SetMissing(b.Id, true);
        var vm = new LibraryViewModel(_lib, () => [], new FakeDialogs(), x => x(), _time);
        var asked = new List<LibraryTrack>();
        vm.ReanalyzeRequested += (_, t) => asked.Add(t);
        int canChanged = 0;
        vm.ReanalyzeCommand.CanExecuteChanged += (_, _) => canChanged++;

        Assert.False(vm.ReanalyzeCommand.CanExecute(null));
        vm.SelectedRow = vm.Rows.Single(r => r.Id == b.Id);
        Assert.False(vm.ReanalyzeCommand.CanExecute(null));
        vm.SelectedRow = vm.Rows.Single(r => r.Id == a.Id);
        Assert.True(vm.ReanalyzeCommand.CanExecute(null));
        Assert.True(canChanged >= 2);

        vm.ReanalyzeCommand.Execute(null);
        Assert.Equal([a.Id], asked.Select(t => t.Id));

        // 受け手がいなくても落ちない
        var vm2 = new LibraryViewModel(_lib, () => [], new FakeDialogs(), x => x(), _time)
        {
            SelectedRow = null,
        };
        vm2.SelectedRow = vm2.Rows.Single(r => r.Id == a.Id);
        vm2.ReanalyzeCommand.Execute(null);
    }
}
