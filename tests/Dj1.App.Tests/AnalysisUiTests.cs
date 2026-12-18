using Avalonia.Controls;
using Avalonia.Headless;
using Dj1.Analysis.Models;
using Dj1.App.Controls;
using Avalonia.VisualTree;
using Dj1.App.Hosting;
using Dj1.App.Views;
using Dj1.Core.Settings;
using Dj1.Library;
using Dj1.Library.Models;
using Dj1.Library.Scanning;
using Dj1.Tests.Shared;
using Dj1.ViewModels;
using Dj1.ViewModels.Analysis;
using Dj1.ViewModels.Library;
using MusicSoftware.Audio.Abstractions;

namespace Dj1.App.Tests;

/// <summary>
/// 解析の組み立て（AppHost）と画面（設定の「解析」のページ・曲一覧の右クリック）のテスト。
/// テスト仕様書 解析_テスト仕様書.md 4章 T-A80〜。
/// </summary>
public sealed class AnalysisUiTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dj1-anui-" + Guid.NewGuid().ToString("N"));
    private readonly FixedTime _time = new(new DateTimeOffset(2026, 12, 16, 12, 0, 0, TimeSpan.FromHours(9)));
    private readonly FakeOutputDevice _master = new();
    private readonly FakeOutputDevice _cue = new();
    private readonly MemorySettingsStore _store = new();
    private readonly ListLogger _log = new();
    private readonly List<Action> _posted = [];
    private int _opened;

    public AnalysisUiTests()
    {
        Directory.CreateDirectory(_dir);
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

    private MusicLibrary NewLibrary() => new(Path.Combine(_dir, "library"), new ListLogger(), new StubTagReader(), _time);

    private LibraryTrack AddSong(MusicLibrary lib, string name)
    {
        string path = Path.Combine(_dir, "music", name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "x");
        return lib.Tracks.Add(path, TrackTags.FromFileName(name), TrackSources.Local);
    }

    /// <summary>曲を開くと必ず失敗する（解析は「失敗」になる）組み立て。</summary>
    private AppHost Host(MusicLibrary? lib, Func<SettingsViewModel, Task<bool>>? show = null, bool withOpen = true, bool withFolder = true) =>
        new(new AppHostOptions
        {
            MasterDevice = _master,
            CueDevice = _cue,
            Settings = _store,
            Logger = _log,
            Time = _time,
            Dialogs = new FakeDialogs { Settings = show ?? (_ => Task.FromResult(false)) },
            CreateUpdateClient = _ => new FakeUpdateClient(),
            RequestShutdown = () => { },
            Post = a =>
            {
                lock (_posted)
                {
                    _posted.Add(a);
                }
            },
            Library = lib,
            LibraryDialogs = new StubDialogs(),
            OpenForAnalysis = withOpen
                ? _ =>
                {
                    Interlocked.Increment(ref _opened);
                    throw new IOException("開けない");
                }
                : null,
            AnalysisFolder = withFolder ? Path.Combine(_dir, "analysis") : null,
        });

    /// <summary>画面のスレッドに来た処理を動かしながら、条件が揃うまで待つ。</summary>
    private async Task RunUntil(Func<bool> condition)
    {
        for (int i = 0; i < 500; i++)
        {
            Action[] actions;
            lock (_posted)
            {
                actions = [.. _posted];
                _posted.Clear();
            }

            foreach (Action a in actions)
            {
                a();
            }

            if (condition())
            {
                return;
            }

            await Task.Delay(10);
        }

        Assert.True(condition());
    }

    [Fact]
    public async Task T_A80_起動すると未解析の曲を裏で解析し_失敗は一覧で線になり_右クリックでやり直せる()
    {
        var lib = NewLibrary();
        var a = AddSong(lib, "a.mp3");
        using var host = Host(lib);
        MainViewModel main = host.Start();
        LibraryViewModel library = main.Library!;
        Assert.NotNull(host.Analysis);
        Assert.Equal(KeyNotation.Name, library.KeyNotation);
        Assert.All(main.Decks, d => Assert.Same(lib.Cues, d.CueStore));   // キュー点はライブラリへ保存

        await RunUntil(() => library.Rows.Single().BpmText == TrackRowViewModel.FailedText);
        Assert.True(host.Analysis!.IsFailed(a.Id));
        Assert.Equal(TrackRowViewModel.FailedText, library.Rows.Single().KeyText);
        Assert.Equal(1, _opened);

        library.SelectedRow = library.Rows.Single();
        library.ReanalyzeCommand.Execute(null);
        await RunUntil(() => Volatile.Read(ref _opened) == 2);
    }

    // 判定: 曲を開く処理がある && 保存先がある（ライブラリがないときは作らない）
    [Theory]
    [InlineData(true, true, false, false)]
    [InlineData(false, true, true, false)]
    [InlineData(true, false, true, false)]
    [InlineData(false, false, true, false)]
    [InlineData(true, true, true, true)]
    public async Task T_A81_解析の部品がそろったときだけ解析とつなぐ(bool hasLibrary, bool withOpen, bool withFolder, bool linked)
    {
        // 1 行目は「ライブラリなし」。ほかはライブラリありで、開く処理・保存先の組み合わせ
        using var host = Host(hasLibrary ? NewLibrary() : null, async vm =>
        {
            Assert.Equal(linked, vm.Analysis is not null);
            Assert.Equal(linked, vm.Pages[SettingsViewModel.AnalysisPageIndex].IsAvailable);
            return await Task.FromResult(true);
        }, withOpen, withFolder);
        host.Start();

        Assert.Equal(linked, host.Analysis is not null);
        Assert.True(await host.OpenSettingsAsync());
    }

    // 判定: 保存した → 設定に入れ、範囲・表記を使う（保存しなければ変えない）
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task T_A82_設定の解析のページを保存すると範囲と表記を使う(bool save)
    {
        var lib = NewLibrary();
        using var host = Host(lib, vm =>
        {
            vm.Analysis!.SelectedRange = vm.Analysis.RangeChoices[3];
            vm.Analysis.WhilePlaying = false;
            vm.Analysis.SelectedNotation = AnalysisSettingsViewModel.NotationChoices[1];
            return Task.FromResult(save);
        });
        MainViewModel main = host.Start();

        Assert.Equal(save, await host.OpenSettingsAsync());

        Assert.Equal(save ? 88 : 70, host.Settings.Analysis.BpmMin);
        Assert.Equal(save ? 175 : 180, host.Analysis!.Queue.Options.BpmMax);
        Assert.Equal(!save, host.Analysis.Queue.WhilePlaying);
        Assert.Equal(save ? KeyNotation.Circle : KeyNotation.Name, main.Library!.KeyNotation);
        Assert.Equal(save, _store.Sections.ContainsKey(Dj1SettingsService.AnalysisSection));
    }

    [Fact]
    public void T_A83_保存済みの設定で始め_終わると解析も止める()
    {
        _store.Sections[Dj1SettingsService.AnalysisSection] = new AnalysisSettings { BpmMin = 98, BpmMax = 195, WhilePlaying = false };
        _store.Sections[Dj1SettingsService.DisplaySection] = new DisplaySettings { KeyNotation = KeyNotation.Circle };
        var host = Host(NewLibrary());
        MainViewModel main = host.Start();
        Assert.Equal(98, host.Analysis!.Queue.Options.BpmMin);
        Assert.False(host.Analysis.Queue.WhilePlaying);
        Assert.Equal(KeyNotation.Circle, main.Library!.KeyNotation);

        host.Dispose();
        Assert.Throws<ObjectDisposedException>(() => host.Analysis.Queue.Start());
    }

    // ---- 画面 ----

    private static T Find<T>(Control root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name) ?? throw new InvalidOperationException(name);

    [Fact]
    public void T_A84_設定の解析のページ() => Ui.Run(() =>
    {
        var analysis = new AnalysisSettingsViewModel(new AnalysisSettings { BpmMin = 60, BpmMax = 150 }, KeyNotation.Circle);
        var vm = new SettingsViewModel(new AudioSettings(), Array.Empty<AudioDeviceInfo>(), false, (_, _) => { }) { Analysis = analysis };
        var w = new SettingsWindow { DataContext = vm };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.False(Find<StackPanel>(w, "AnalysisPage").IsEffectivelyVisible);

        Find<ListBox>(w, "PageList").SelectedIndex = SettingsViewModel.AnalysisPageIndex;
        Ui.Flush();
        Assert.True(Find<StackPanel>(w, "AnalysisPage").IsEffectivelyVisible);
        Assert.False(Find<StackPanel>(w, "AudioPage").IsEffectivelyVisible);
        var range = Find<ComboBox>(w, "BpmRangeCombo");
        Assert.Equal(AnalysisSettingsViewModel.Presets.Count + 1, range.ItemCount);
        Assert.Same(analysis.SelectedRange, range.SelectedItem);
        Assert.Same(analysis.SelectedNotation, Find<ComboBox>(w, "KeyNotationCombo").SelectedItem);

        range.SelectedIndex = 4;
        Find<ComboBox>(w, "KeyNotationCombo").SelectedIndex = 0;
        Find<CheckBox>(w, "WhilePlayingBox").IsChecked = false;
        Ui.Flush();
        Assert.Equal((98, 195, false), (analysis.BuildResult().BpmMin, analysis.BuildResult().BpmMax, analysis.WhilePlaying));
        Assert.Equal(KeyNotation.Name, analysis.SelectedNotation.Value);
        w.Close();
    });

    [Fact]
    public void T_A85_解析のページがないときは準備中() => Ui.Run(() =>
    {
        var vm = new SettingsViewModel(new AudioSettings(), Array.Empty<AudioDeviceInfo>(), false, (_, _) => { });
        var w = new SettingsWindow { DataContext = vm };
        w.Show();
        Find<ListBox>(w, "PageList").SelectedIndex = SettingsViewModel.AnalysisPageIndex;
        Ui.Flush();
        Assert.False(Find<StackPanel>(w, "AnalysisPage").IsEffectivelyVisible);
        Assert.True(Find<TextBlock>(w, "PreparingPage").IsEffectivelyVisible);
        w.Close();
    });

    [Fact]
    public void T_A86_曲一覧の右クリックに解析し直すがある() => Ui.Run(() =>
    {
        var lib = NewLibrary();
        AddSong(lib, "a.mp3");
        var settings = new Dj1Settings();
        var main = new MainViewModel(settings, _ => { }, _time);
        var library = new LibraryViewModel(lib, () => [], new StubDialogs(), a => a(), _time);
        main.Library = library;
        var w = new MainWindow { DataContext = main, Width = 1600, Height = 900 };
        w.Show();
        Ui.Flush();

        var list = Find<ListBox>(w, "TrackList");
        library.SelectedRow = library.Rows.Single();
        list.ContextMenu!.Open(list);
        Ui.Flush();
        MenuItem item = list.ContextMenu.Items.OfType<MenuItem>().Single(m => m.Name == "ReanalyzeMenu");
        Assert.Same(library.ReanalyzeCommand, item.Command);
        Assert.True(item.IsEffectivelyEnabled);
        list.ContextMenu.Close();
        w.Close();
    });

    // ---- デッキ（PR ❷ 後半） ----

    [Fact]
    public async Task T_A94_デッキとつなぎ_演奏中を解析に知らせ_表記を設定から入れる()
    {
        _store.Sections[Dj1SettingsService.DisplaySection] = new DisplaySettings { KeyNotation = KeyNotation.Circle };
        using var host = Host(NewLibrary(), vm =>
        {
            vm.Analysis!.SelectedNotation = AnalysisSettingsViewModel.NotationChoices[0];
            return Task.FromResult(true);
        });
        MainViewModel main = host.Start();
        Assert.All(main.Decks, d => Assert.Equal(KeyNotation.Circle, d.KeyNotation));
        Assert.False(host.Analysis!.Queue.IsPlaying);

        main.IsPerforming = true;
        Assert.True(host.Analysis.Queue.IsPlaying);
        main.NoticeText = "ほかの値";   // 演奏中か以外の変化は知らせない
        Assert.True(host.Analysis.Queue.IsPlaying);
        main.IsPerforming = false;
        Assert.False(host.Analysis.Queue.IsPlaying);

        Assert.True(await host.OpenSettingsAsync());
        Assert.All(main.Decks, d => Assert.Equal(KeyNotation.Name, d.KeyNotation));
    }

    [Fact]
    public void T_A95_小節の線の位置_間が狭ければ間引く()
    {
        Assert.Throws<ArgumentNullException>(() => BandWaveformView.BarLinePositions(null!, 10, 100));
        var grid = new BeatGrid(120, 0.1);
        Assert.Empty(BandWaveformView.BarLinePositions(grid, 0, 100));
        Assert.Empty(BandWaveformView.BarLinePositions(grid, 10, 0));

        // 1 拍 0.5 秒・1 小節 2 秒 → 1000 ピクセルで 200 ピクセルごと
        Assert.Equal([10.0, 210, 410, 610, 810], BandWaveformView.BarLinePositions(grid, 10, 1000).Select(x => Math.Round(x, 6)));

        // 600 秒を 100 ピクセル → 8 ピクセル以上になるまで 2 倍ずつ（128 拍＝64 秒ごと）
        var thin = BandWaveformView.BarLinePositions(grid, 600, 100);
        Assert.Equal(10, thin.Count);
        Assert.True(thin[1] - thin[0] >= BandWaveformView.MinLineSpacing);
    }

    [Fact]
    public void T_A96_1列の一番大きい値()
    {
        Assert.Throws<ArgumentNullException>(() => BandWaveformView.PeakOf(null!, 0, 1));
        byte[] v = [10, 255, 30];
        Assert.Equal(1.0, BandWaveformView.PeakOf(v, 1, 3));
        Assert.Equal(10 / 255.0, BandWaveformView.PeakOf(v, -5, 1));   // 前にはみ出した分は無視
        Assert.Equal(30 / 255.0, BandWaveformView.PeakOf(v, 2, 99));    // 後ろにはみ出した分も無視
        Assert.Equal(0, BandWaveformView.PeakOf(v, 2, 2));
    }

    [Fact]
    public void T_A97_波形と線を描く_無いときは描かない() => Ui.Run(() =>
    {
        var wave = new WaveformData([.. Enumerable.Range(0, 300).Select(i => (byte)(i % 256))], new byte[300], new byte[300]);
        var full = new BandWaveformView { Width = 200, Height = 40, Waveform = wave, Grid = new BeatGrid(120, 0), Duration = 2, Progress = 0.5 };
        var linesOnly = new BandWaveformView { Width = 200, Height = 40, Grid = new BeatGrid(120, 0), Duration = 2 };
        var empty = new BandWaveformView { Width = 200, Height = 40, Waveform = WaveformData.Empty };
        var w = new Window { Content = new StackPanel { Children = { full, linesOnly, empty } }, Width = 220, Height = 220 };
        w.Show();
        Ui.Flush();
        using var frame = w.CaptureRenderedFrame();
        Assert.NotNull(frame);
        Assert.Equal(0.5, full.Progress);
        w.Close();
    });

    [Fact]
    public void T_A98_デッキ欄に解析の絵を重ね_マウスは全体波形に通す() => Ui.Run(() =>
    {
        var main = new MainViewModel(new Dj1Settings(), _ => { }, _time);
        var w = new MainWindow { DataContext = main, Width = 1600, Height = 900 };
        w.Show();
        Ui.Flush();
        var band = w.GetVisualDescendants().OfType<BandWaveformView>().First(c => c.Name == "BandOverview");
        Assert.False(band.IsHitTestVisible);
        Assert.Null(band.Waveform);

        var wave = new WaveformData([1, 2], [3, 4], [5, 6]);
        main.Deck1.ApplyAnalysis(new AnalysisResult(AnalysisStatus.Done, 60, new BeatGrid(128, 0), null, wave));
        Ui.Flush();
        Assert.Same(wave, band.Waveform);
        Assert.Equal(new BeatGrid(128, 0), band.Grid);
        w.Close();
    });
}
