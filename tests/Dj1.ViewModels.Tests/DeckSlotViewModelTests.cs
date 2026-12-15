using System.ComponentModel;
using Dj1.Core.Settings;
using Dj1.Engine.Decks;
using Dj1.Tests.Shared;

namespace Dj1.ViewModels.Tests;

/// <summary>デッキの欄の中身（デッキ_テスト仕様書 3.5）。</summary>
public class DeckSlotViewModelTests
{
    private readonly FixedTime _time = new(DateTimeOffset.UnixEpoch);
    private readonly DeckSettings _settings = new();
    private readonly StubDecoder _decoder = new();
    private IAudioFilePicker? _picker;

    private DeckSlotViewModel Create(int number = 1) => new(new DeckPlayer(number, _decoder), _settings, _time, () => _picker);

    /// <summary>読み込んで、音声スレッドの代わりに読み出して載せる。</summary>
    private static async Task<DeckSlotViewModel> Loaded(DeckSlotViewModel vm, string path = "/music/曲A.wav", string? title = null, string? artist = null)
    {
        await vm.LoadFileAsync(path, title, artist);
        Pump(vm);
        return vm;
    }

    private static void Pump(DeckSlotViewModel vm, int frames = 480)
    {
        vm.Deck.Read(new float[frames * 2]);
        vm.Refresh();
    }

    [Fact]
    public void 引数がnullなら例外()
    {
        var deck = new DeckPlayer(1, _decoder);
        Assert.Throws<ArgumentNullException>(() => new DeckSlotViewModel(null!, _settings, _time, () => null));
        Assert.Throws<ArgumentNullException>(() => new DeckSlotViewModel(deck, null!, _time, () => null));
        Assert.Throws<ArgumentNullException>(() => new DeckSlotViewModel(deck, _settings, null!, () => null));
        Assert.Throws<ArgumentNullException>(() => new DeckSlotViewModel(deck, _settings, _time, null!));
    }

    [Fact]
    public void 作った直後は曲なしの表示で設定のテンポの幅とキー固定を使う()
    {
        _settings.TempoRange = 16;
        _settings.KeyLockDefault = false;
        var vm = Create(3);
        Assert.Equal(3, vm.Number);
        Assert.Equal("デッキ 3", vm.Title);
        Assert.Equal("デッキ 3", vm.AccessibleName);
        Assert.Equal(DeckSlotViewModel.NoTrackText, vm.TrackTitle);
        Assert.Equal(string.Empty, vm.Artist);
        Assert.Equal("0:00.0", vm.ElapsedText);
        Assert.Equal("-0:00.0", vm.RemainingText);
        Assert.Equal(16, vm.TempoRange);
        Assert.Equal(-16, vm.TempoMinimum);
        Assert.Equal("±16%", vm.TempoRangeText);
        Assert.False(vm.KeyLock);
        Assert.Equal("—", vm.BpmText);
        Assert.Equal("—", vm.KeyText);
        Assert.Empty(vm.Peaks);
        Assert.False(vm.HasTrack);
        Assert.False(vm.HasError);
        vm.Refresh();
        Assert.Equal(0, vm.Progress);
        Assert.Equal(0, vm.CueProgress);
    }

    [Fact]
    public void 設定のテンポの幅が正しくなければ10()
    {
        _settings.TempoRange = 7;
        Assert.Equal(10, Create().TempoRange);
    }

    [Fact]
    public async Task 読み込み中の表示から曲名とアーティストの表示になる()
    {
        var gate = new ManualResetEventSlim();
        _decoder.Handler = (_, _) =>
        {
            gate.Wait();
            return StubDecoder.Track(2);
        };
        var vm = Create();
        await Assert.ThrowsAnyAsync<ArgumentException>(() => vm.LoadFileAsync(string.Empty));
        var task = vm.LoadFileAsync("/music/曲A.wav", "曲名", "歌手");
        Assert.True(vm.IsLoading);
        Assert.Equal(DeckSlotViewModel.LoadingText, vm.TrackTitle);
        gate.Set();
        await task;
        Pump(vm);
        Assert.True(vm.HasTrack);
        Assert.False(vm.IsLoading);
        Assert.Equal("曲名", vm.TrackTitle);
        Assert.Equal("歌手", vm.Artist);
        Assert.Equal(DeckSlotViewModel.OverviewBins, vm.Peaks.Length);
        Assert.Equal("-0:02.0", vm.RemainingText);
    }

    [Fact]
    public async Task 曲名を渡さなければファイル名を曲名にする()
    {
        var vm = await Loaded(Create());
        Assert.Equal("曲A", vm.TrackTitle);
        Assert.Equal(string.Empty, vm.Artist);
    }

    [Fact]
    public async Task 再生中は読み込めないと知らせ5秒で消える()
    {
        var vm = await Loaded(Create());
        vm.PlayPauseCommand.Execute(null);
        Pump(vm);
        Assert.True(vm.IsPlaying);
        await vm.LoadFileAsync("/music/b.wav");
        Assert.True(vm.HasError);
        Assert.Equal("再生中は読み込めません（止めてから読み込んでください）", vm.ErrorText);
        Assert.Equal("曲A", vm.TrackTitle);

        // 同じ知らせをもう一度出しても変わらない
        int changes = 0;
        vm.PropertyChanged += (_, e) => changes += e.PropertyName == nameof(DeckSlotViewModel.ErrorText) ? 1 : 0;
        await vm.LoadFileAsync("/music/b.wav");
        Assert.Equal(0, changes);

        _time.Now += TimeSpan.FromSeconds(4.9);
        vm.Refresh();
        Assert.True(vm.HasError);
        _time.Now += TimeSpan.FromSeconds(0.1);
        vm.Refresh();
        Assert.False(vm.HasError);
        Assert.Null(vm.ErrorText);
    }

    [Fact]
    public async Task 読めなければ理由を知らせ前の曲名に戻す()
    {
        var vm = await Loaded(Create());
        _decoder.Handler = (_, _) => throw new TrackLoadException("ファイルが見つかりません");
        await vm.LoadFileAsync("/music/b.wav");
        vm.Refresh();
        Assert.Equal("読み込めませんでした（ファイルが見つかりません）", vm.ErrorText);
        Assert.Equal("曲A", vm.TrackTitle);
    }

    [Fact]
    public async Task 取りやめた読み込みは何も知らせない()
    {
        var started = new ManualResetEventSlim();
        _decoder.Handler = (_, token) =>
        {
            started.Set();
            token.WaitHandle.WaitOne();
            throw new OperationCanceledException(token);
        };
        var vm = Create();
        var first = vm.LoadFileAsync("/music/a.wav");
        started.Wait();
        _decoder.Handler = (_, _) => StubDecoder.Track(1);
        var second = vm.LoadFileAsync("/music/b.wav", "B");
        await Task.WhenAll(first, second);
        Pump(vm);
        Assert.False(vm.HasError);
        Assert.Equal("B", vm.TrackTitle);
    }

    [Fact]
    public async Task 画面を通さずに載った曲は曲名なし()
    {
        var vm = Create();
        await vm.Deck.LoadAsync("/music/a.wav");
        Pump(vm);
        Assert.True(vm.HasTrack);
        Assert.Equal(string.Empty, vm.TrackTitle);
        Assert.Equal(string.Empty, vm.Artist);
    }

    [Fact]
    public async Task 曲を下ろすと曲なしの表示に戻る()
    {
        var vm = await Loaded(Create());
        vm.Bpm = 128;
        vm.KeyText = "Am";
        vm.EjectCommand.Execute(null);
        Pump(vm);
        Assert.False(vm.HasTrack);
        Assert.Equal(DeckSlotViewModel.NoTrackText, vm.TrackTitle);
        Assert.Empty(vm.Peaks);
        Assert.Equal("—", vm.BpmText);
        Assert.Equal("—", vm.KeyText);
    }

    [Fact]
    public async Task PLAYとCUEのボタンが光る()
    {
        var vm = await Loaded(Create());
        vm.KeyLock = false;
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        vm.CueDownCommand.Execute(null);
        Pump(vm);
        Assert.True(vm.IsCuePreview);
        Assert.False(vm.IsPlaying);
        Assert.Contains(nameof(DeckSlotViewModel.IsCuePreview), changed);
        vm.CueUpCommand.Execute(null);
        Pump(vm);
        Assert.False(vm.IsCuePreview);
        vm.PlayPauseCommand.Execute(null);
        Pump(vm, 4800);
        Assert.True(vm.IsPlaying);
        Assert.Equal(DeckState.Playing, vm.State);
        Assert.Equal("0:00.1", vm.ElapsedText);
        Assert.Equal("-0:00.9", vm.RemainingText);
        Assert.Equal(0.1, vm.Progress, 3);
        Assert.Equal(36 * 0.1 / 1.8 * 10, vm.JogAngle, 3);
    }

    [Fact]
    public async Task 全体波形のクリックでその位置へ移動しCUE点の位置も出す()
    {
        var vm = Create();
        Assert.False(vm.SeekCommand.CanExecute(0.5));
        await Loaded(vm);
        Assert.False(vm.SeekCommand.CanExecute("0.5"));
        Assert.True(vm.SeekCommand.CanExecute(0.5));
        vm.SeekCommand.Execute(0.5);
        Pump(vm, 1);
        Assert.Equal(0.5, vm.Progress, 3);
        vm.CueDownCommand.Execute(null);
        vm.CueUpCommand.Execute(null);
        Pump(vm, 1);
        Assert.Equal(0.5, vm.CueProgress, 3);
    }

    [Fact]
    public async Task ジョグは止めているときは位置を動かし再生中は速さを揺らす()
    {
        var vm = await Loaded(Create());
        Assert.False(vm.JogCommand.CanExecute(null));
        vm.JogCommand.Execute(100.0);
        Pump(vm, 1);
        Assert.Equal(100 * DeckSlotViewModel.JogSecondsPerPixel, vm.Deck.PositionSeconds, 3);

        vm.PlayPauseCommand.Execute(null);
        Pump(vm, 1);
        vm.JogCommand.Execute(10.0);
        Assert.Equal(10 * DeckSlotViewModel.JogBendPerPixel, vm.Deck.BendPercent, 6);

        // 手を止めると少しずつ戻り、離すと 0
        vm.Refresh();
        Assert.Equal(5 * DeckSlotViewModel.JogBendDecay, vm.Deck.BendPercent, 6);
        vm.JogEndCommand.Execute(null);
        Assert.Equal(0, vm.Deck.BendPercent);
    }

    [Fact]
    public void テンポを変えると表示とBPMが変わる()
    {
        var vm = Create();
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        vm.Bpm = 120;
        Assert.Equal(120, vm.Bpm);
        Assert.Equal("120.0", vm.BpmText);
        vm.TempoPercent = 5;
        Assert.Equal("+5.00%", vm.TempoText);
        Assert.Equal("126.0", vm.BpmText);
        Assert.Contains(nameof(DeckSlotViewModel.TempoText), changed);

        // 幅の外は幅に収め、同じ値なら知らせない
        vm.TempoPercent = 30;
        Assert.Equal(10, vm.TempoPercent);
        changed.Clear();
        vm.TempoPercent = 20;
        Assert.DoesNotContain(nameof(DeckSlotViewModel.TempoText), changed);
        vm.Bpm = 120;
        Assert.DoesNotContain(nameof(DeckSlotViewModel.BpmText), changed);

        vm.ResetTempoCommand.Execute(null);
        Assert.Equal("0.00%", vm.TempoText);
    }

    [Fact]
    public void テンポの幅を順に変え狭まればテンポも収める()
    {
        var vm = Create();
        vm.TempoPercent = 8;
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        vm.CycleTempoRangeCommand.Execute(null);
        Assert.Equal("±16%", vm.TempoRangeText);
        Assert.DoesNotContain(nameof(DeckSlotViewModel.TempoText), changed);
        vm.CycleTempoRangeCommand.Execute(null);
        Assert.Equal(50, vm.TempoRange);
        vm.CycleTempoRangeCommand.Execute(null);
        Assert.Equal(6, vm.TempoRange);
        Assert.Equal(6, vm.TempoPercent);
        Assert.Contains(nameof(DeckSlotViewModel.TempoText), changed);
        Assert.Contains(nameof(DeckSlotViewModel.TempoMinimum), changed);
        vm.CycleTempoRangeCommand.Execute(null);
        Assert.Equal(10, vm.TempoRange);
    }

    [Fact]
    public void キー固定を切り替える()
    {
        var vm = Create();
        int count = 0;
        vm.PropertyChanged += (_, e) => count += e.PropertyName == nameof(DeckSlotViewModel.KeyLock) ? 1 : 0;
        Assert.True(vm.KeyLock);
        vm.ToggleKeyLockCommand.Execute(null);
        Assert.False(vm.KeyLock);
        Assert.False(vm.Deck.KeyLock);
        vm.KeyLock = false;
        Assert.Equal(1, count);
    }

    [Fact]
    public void キーの表示は空なら線()
    {
        var vm = Create();
        vm.KeyText = "Am";
        Assert.Equal("Am", vm.KeyText);
        vm.KeyText = null!;
        Assert.Equal("—", vm.KeyText);
        vm.KeyText = string.Empty;
        Assert.Equal("—", vm.KeyText);
    }

    [Fact]
    public async Task 開くボタンは選んだファイルを読み込む()
    {
        var vm = Create(2);

        // 選ぶ画面がまだ無い・やめたときは何もしない
        vm.OpenFileCommand.Execute(null);
        var picker = new StubPicker();
        _picker = picker;
        vm.OpenFileCommand.Execute(null);
        await picker.Done.Task;
        Assert.Equal("デッキ 2 に読み込む曲", picker.Titles.Single());
        Assert.False(vm.IsLoading);

        picker.Result = "/music/曲B.wav";
        picker.Done = new TaskCompletionSource();
        vm.OpenFileCommand.Execute(null);
        await picker.Done.Task;
        await Task.Delay(10);
        for (int i = 0; i < 100 && vm.Deck.State != DeckState.Paused; i++)
        {
            await Task.Delay(10);
            Pump(vm);
        }

        Assert.Equal("曲B", vm.TrackTitle);
    }

    [Theory]
    [InlineData(0, "0:00.0")]
    [InlineData(-3, "0:00.0")]
    [InlineData(65.47, "1:05.4")]
    [InlineData(600, "10:00.0")]
    public void 時間の表示(double seconds, string expected) => Assert.Equal(expected, DeckSlotViewModel.FormatTime(seconds));

    [Theory]
    [InlineData(1.5, "+1.50%")]
    [InlineData(-0.25, "-0.25%")]
    [InlineData(0, "0.00%")]
    public void テンポの表示(double percent, string expected) => Assert.Equal(expected, DeckSlotViewModel.FormatTempo(percent));

    [Fact]
    public void 表示するかを変えると知らせる()
    {
        var vm = Create();
        var changed = new List<string?>();
        ((INotifyPropertyChanged)vm).PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        vm.IsVisible = true;
        Assert.True(vm.IsVisible);
        Assert.Contains(nameof(DeckSlotViewModel.IsVisible), changed);
    }
}

/// <summary>偽物の曲の読み込み。</summary>
internal sealed class StubDecoder : ITrackDecoder
{
    public Func<string, CancellationToken, TrackAudio> Handler { get; set; } = (_, _) => Track(1);

    public static TrackAudio Track(double seconds)
    {
        var s = new float[(int)(seconds * TrackAudio.SampleRate) * 2];
        Array.Fill(s, 0.5f);
        return TrackAudio.FromSamples(s);
    }

    public TrackAudio Decode(string path, CancellationToken cancellationToken) => Handler(path, cancellationToken);
}

/// <summary>偽物のファイル選択。</summary>
internal sealed class StubPicker : IAudioFilePicker
{
    public string? Result { get; set; }

    public List<string> Titles { get; } = [];

    public TaskCompletionSource Done { get; set; } = new();

    public Task<string?> PickAudioFileAsync(string title)
    {
        Titles.Add(title);
        Done.TrySetResult();
        return Task.FromResult(Result);
    }
}
