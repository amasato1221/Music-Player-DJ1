using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Dj1.App.Hosting;
using Dj1.App.Views;
using Dj1.Core.Settings;
using Dj1.Engine.Decks;
using Dj1.Engine.Recording;
using Dj1.Library;
using Dj1.Library.Models;
using Dj1.Library.Scanning;
using Dj1.Tests.Shared;
using Dj1.ViewModels;
using Dj1.ViewModels.Library;
using Dj1.ViewModels.Recording;
using Dj1.ViewModels.Shortcuts;
using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Core.Platform;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.Shortcuts;
using ShortcutSettingsViewModel = MusicSoftware.Core.ViewModels.ShortcutSettingsViewModel;

namespace Dj1.App.Tests;

/// <summary>
/// 説明書（PDF）に載せる画面の写真を撮る（説明書 テスト仕様書 T-M21〜M23、docs/02_詳細設計書.md 9.3）。
/// 保存先は リポジトリの TestResults/manual-shots。写真と同じ名前の .json に、名前（x:Name）の付いた部品の位置を書く
/// （説明書の番号の枠に使う。同じ名前の部品が複数あれば画面の上・左のもの＝デッキ 1 のもの）。
/// 最後に、原稿（docs/説明書/*.md）の <c>::: screen</c> の番号がすべて写真に写っているかを確かめる。
/// </summary>
public sealed class ManualScreenshotTests : IDisposable
{
    /// <summary>写真の幅</summary>
    internal const double ShotWidth = 1400;

    /// <summary>写真の高さ</summary>
    internal const double ShotHeight = 880;

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dj1-manual-" + Guid.NewGuid().ToString("N"));
    private readonly FixedTime _time = new(new DateTimeOffset(2026, 12, 21, 21, 30, 0, TimeSpan.FromHours(9)));

    public ManualScreenshotTests()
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

    /// <summary>リポジトリの TestResults/manual-shots。</summary>
    internal static string OutputDir => Path.Combine(RepositoryRoot(), "TestResults", "manual-shots");

    private sealed class SampleDecoder : ITrackDecoder
    {
        public TrackAudio Decode(string path, CancellationToken cancellationToken)
        {
            // 写真の全体波形が平らにならないよう、強弱のある音にする（4 分）
            const int seconds = 240;
            var samples = new float[TrackAudio.SampleRate * seconds * 2];
            for (int i = 0; i < samples.Length; i += 2)
            {
                double t = (double)(i / 2) / TrackAudio.SampleRate;
                float v = (float)(0.6 * Math.Sin(t * 2 * Math.PI * 2) * Math.Sin(t * 2 * Math.PI * 0.05) * (0.5 + 0.5 * Math.Sin(t * 0.7)));
                samples[i] = v;
                samples[i + 1] = v;
            }

            return TrackAudio.FromSamples(samples);
        }
    }

    private sealed class NoDispatcher : IUiDispatcher
    {
        public void Post(Action action) => action();

        public bool CheckAccess() => true;
    }

    [Fact]
    public void T_M21_説明書の画面写真を撮る() => Ui.RunAsync(async () =>
    {
        Directory.CreateDirectory(OutputDir);
        var written = new List<string>();
        var (window, vm) = await OpenMainAsync();

        written.Add(Save(window, "01_メイン画面"));
        vm.SetLayoutCommand.Execute(ScreenLayout.Waveform);
        vm.IsFxOpen = true;
        Ui.Flush();
        written.Add(Save(window, "02_波形大とFX"));
        vm.IsFxOpen = false;
        vm.SetLayoutCommand.Execute(ScreenLayout.Library);
        Ui.Flush();
        written.Add(Save(window, "03_ライブラリ大"));
        vm.SetLayoutCommand.Execute(ScreenLayout.Standard);
        vm.SetFourDecksCommand.Execute(null);
        Ui.Flush();
        written.Add(Save(window, "04_4デッキ"));
        vm.SetTwoDecksCommand.Execute(null);
        Ui.Flush();

        written.Add(await ShotDialogAsync(window, new SettingsViewModel(new AudioSettings(), [new AudioDeviceInfo("spk", "スピーカー", true)], false, (_, _) => { }), "10_設定"));
        written.Add(await ShotRecordingAsync(window));
        written.Add(await ShotKeyBindingsAsync(window));
        written.Add(await ShotHelpAsync(window));
        window.Close();

        Assert.All(written, f => Assert.True(File.Exists(f)));
        Assert.All(written, f => Assert.True(File.Exists(Path.ChangeExtension(f, ".json"))));
    });

    /// <summary>原稿の画面写真の番号が、撮った写真に写っている部品を指しているか（T-M22）。写真の名前も撮ったものだけか。</summary>
    [Fact]
    public void T_M22_原稿の番号は写真に写っている部品を指す() => Ui.RunAsync(async () =>
    {
        var (window, _) = await OpenMainAsync();
        window.Close();
        string folder = Path.Combine(RepositoryRoot(), "docs", "説明書");
        var known = new HashSet<string>(StringComparer.Ordinal)
        {
            "01_メイン画面", "02_波形大とFX", "03_ライブラリ大", "04_4デッキ", "10_設定", "11_録音の保存", "12_キー割り当て", "13_ヘルプ",
        };
        var problems = new List<string>();
        foreach ((string file, string shot, string target) in ScreenMarks(folder))
        {
            if (!known.Contains(shot))
            {
                problems.Add($"{file}: 写真「{shot}」は撮っていません");
            }
            else if (File.Exists(Path.Combine(OutputDir, shot + ".json"))
                && !JsonDocument.Parse(File.ReadAllText(Path.Combine(OutputDir, shot + ".json"))).RootElement.GetProperty("targets").TryGetProperty(target, out _))
            {
                problems.Add($"{file}: 写真「{shot}」に部品「{target}」が写っていません");
            }
        }

        Assert.Empty(problems);
        Assert.NotEmpty(ScreenMarks(folder));
    });

    [Theory]
    [InlineData("::: screen 01_メイン画面 メイン画面\n1 TopBar 上部バー\n2 Deck1 デッキ\n:::\n", 2)]
    [InlineData("本文だけ\n", 0)]
    [InlineData("::: screen 01_メイン画面\n:::\n::: screen 04_4デッキ\n3 Mixer ミキサー\n:::\n", 1)]
    public void T_M23_原稿から番号の行を読む(string markdown, int expected)
    {
        string folder = Path.Combine(_dir, "src");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "a.md"), markdown);
        Assert.Equal(expected, ScreenMarks(folder).Count);
    }

    /// <summary>原稿の <c>::: screen 名前</c> の中の「番号 目印 説明」の行（ファイル名・写真の名前・目印）。</summary>
    internal static IReadOnlyList<(string File, string Shot, string Target)> ScreenMarks(string folder)
    {
        var result = new List<(string, string, string)>();
        foreach (string file in Directory.GetFiles(folder, "*.md").Order(StringComparer.Ordinal))
        {
            string? shot = null;
            foreach (string raw in File.ReadAllLines(file))
            {
                string line = raw.Trim();
                if (line.StartsWith("::: screen ", StringComparison.Ordinal))
                {
                    shot = line["::: screen ".Length..].Trim().Split(' ')[0];
                }
                else if (line == ":::")
                {
                    shot = null;
                }
                else if (shot is not null && Regex.Match(line, @"^\d+\s+(\S+)\s") is { Success: true } m)
                {
                    result.Add((Path.GetFileName(file), shot, m.Groups[1].Value));
                }
            }
        }

        return result;
    }

    private async Task<(MainWindow Window, MainViewModel Vm)> OpenMainAsync()
    {
        var lib = new MusicLibrary(Path.Combine(_dir, "library"), new ListLogger(), new StubTagReader(), _time);
        string[] titles = ["Neon Harbor", "Paper Lanterns", "Midnight Circuit", "Glass Garden", "Sunrise Avenue", "Blue Static", "Velvet Room", "Northern Lights"];
        string[] keys = ["Am", "C", "Em", "G", "Dm", "F", "Bm", "D"];
        for (int i = 0; i < titles.Length; i++)
        {
            string path = Path.Combine(_dir, "music", titles[i] + ".mp3");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "x");
            LibraryTrack t = lib.Tracks.Add(path, new TrackTags(titles[i], "DJ1 サンプル", "サンプル集", "House", 240), TrackSources.Local);
            lib.Tracks.SetAnalysis(t.Id, 120 + (i * 2), keys[i]);
        }

        DeckPlayer[] decks = [.. Enumerable.Range(1, 4).Select(n => new DeckPlayer(n, new SampleDecoder()))];
        var mixer = new Dj1.Engine.Mixing.DjMixer();
        var vm = new MainViewModel(new Dj1Settings(), _ => { }, _time, mixer, decks);
        vm.Recording = new MixRecordingViewModel(mixer, vm.Decks, (f, name) => new MixRecorder(f, name), () => _dir, _time);
        vm.Library = new LibraryViewModel(lib, () => [], new StubDialogs(), a => a(), _time);
        vm.Library.SelectedRow = vm.Library.Rows[0];
        var window = new MainWindow { DataContext = vm, Width = ShotWidth, Height = ShotHeight };
        window.Show();
        for (int n = 0; n < 4; n++)
        {
            await vm.Decks[n].LoadFileAsync(Path.Combine(_dir, "music", titles[n] + ".mp3"), titles[n], "DJ1 サンプル");
            decks[n].Read(new float[2]);
            vm.Decks[n].Refresh();
            vm.Decks[n].ApplyAnalysis(new Dj1.Analysis.Models.AnalysisResult(
                Dj1.Analysis.Models.AnalysisStatus.Done, 240, new Dj1.Analysis.Models.BeatGrid(120 + (n * 2), 0.1), Dj1.Analysis.Models.MusicalKey.ParseName(keys[n]), Dj1.Analysis.Models.WaveformData.Empty));
            decks[n].Seek(30 + (n * 12));
            decks[n].Read(new float[2]);
        }

        vm.RefreshDecks();
        Ui.Flush();
        return (window, vm);
    }

    private static async Task<string> ShotDialogAsync(Window owner, SettingsViewModel vm, string name)
    {
        Task<bool> shown = SettingsWindow.ShowAsync(owner, vm);
        Ui.Flush();
        Window w = owner.OwnedWindows.Single();
        string file = Save(w, name);
        w.Close();
        await shown;
        return file;
    }

    private async Task<string> ShotRecordingAsync(Window owner)
    {
        string folder = Path.Combine(_dir, "rec");
        Directory.CreateDirectory(folder);
        string wav = Path.Combine(folder, "録音中.wav");
        File.WriteAllText(wav, "wav");
        TimeSpan d = new(0, 58, 12);
        IReadOnlyList<TracklistEntry> entries =
        [
            new(TimeSpan.Zero, "Neon Harbor", "DJ1 サンプル", "/m/1", 1, TimeSpan.FromMinutes(5)),
            new(TimeSpan.FromSeconds(348), "Paper Lanterns", "DJ1 サンプル", "/m/2", 2, TimeSpan.FromMinutes(5)),
            new(TimeSpan.FromSeconds(680), "Midnight Circuit", "DJ1 サンプル", "/m/3", 1, TimeSpan.FromMinutes(5)),
        ];
        // 保存先は写真に出るので、一時フォルダではなく既定の形（ミュージック/DJ1 録音）にする（保存はしない）。P1 は入っている扱い
        var vm = new RecordingSaveViewModel(new RecordingResult([wav], [d], d, 0, null), entries, "DJ1 録音 2026-12-21 21-30", Path.Combine("ミュージック", RecordingFiles.FolderName))
        {
            P1 = new Dj1.P1Link.Locating.P1Launcher(true, "C:\\local", "C:\\home", (_, _) => { }, _ => true),
            PickFolder = () => Task.FromResult<string?>(null),
        };
        vm.OpenInP1 = true;
        Task shown = new AvaloniaAppDialogs(owner).ShowRecordingSaveAsync(vm);
        Ui.Flush();
        Window w = owner.OwnedWindows.Single();
        string file = Save(w, "11_録音の保存");
        w.Close();
        await shown;
        return file;
    }

    private static async Task<string> ShotKeyBindingsAsync(Window owner)
    {
        var vm = new ShortcutSettingsViewModel(new ShortcutBindings(Dj1Shortcuts.Create(OsKind.Windows)), null, new NoDispatcher());
        vm.SelectedRow = vm.Rows.First(r => r.Command.Id == "Deck1.PlayPause");
        Task<bool> shown = KeyBindingsWindow.ShowAsync(owner, vm);
        Ui.Flush();
        Window w = owner.OwnedWindows.Single();
        string file = Save(w, "12_キー割り当て");
        w.Close();
        await shown;
        return file;
    }

    private static async Task<string> ShotHelpAsync(Window owner)
    {
        var vm = new HelpViewModel("1.0.0", "（ログの場所）", () => "最新版を使用しています", () => Task.CompletedTask) { OpenKeyBindings = () => { }, OpenManual = () => { } };
        Task shown = HelpWindow.ShowAsync(owner, vm);
        Ui.Flush();
        Window w = owner.OwnedWindows.Single();
        string file = Save(w, "13_ヘルプ");
        w.Close();
        await shown;
        return file;
    }

    /// <summary>窓の中身を PNG にし、名前の付いた部品の位置を .json に書く（P1 の ManualBuilder が読む形）。PNG のパスを返す。</summary>
    internal static string Save(Window window, string name)
    {
        Ui.Flush();
        Size size = window.Bounds.Size;
        var pixels = new PixelSize((int)Math.Ceiling(size.Width), (int)Math.Ceiling(size.Height));
        string png = Path.Combine(OutputDir, name + ".png");
        using (var bitmap = new RenderTargetBitmap(pixels, new Vector(96, 96)))
        {
            bitmap.Render(window);
            using FileStream stream = File.Create(png);
            bitmap.Save(stream, new PngBitmapEncoderOptions());
        }

        var targets = new SortedDictionary<string, object>(StringComparer.Ordinal);
        foreach (Control control in window.GetVisualDescendants().OfType<Control>())
        {
            if (!string.IsNullOrEmpty(control.Name) && control.IsEffectivelyVisible && control.Bounds.Width > 0 && !targets.ContainsKey(control.Name)
                && control.TranslatePoint(default, window) is { } p)
            {
                targets[control.Name] = new { x = Math.Round(p.X, 1), y = Math.Round(p.Y, 1), width = Math.Round(control.Bounds.Width, 1), height = Math.Round(control.Bounds.Height, 1) };
            }
        }

        File.WriteAllText(Path.Combine(OutputDir, name + ".json"), JsonSerializer.Serialize(new { width = pixels.Width, height = pixels.Height, targets }));
        return png;
    }

    private static string RepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(dir!.FullName, "Dj1.slnx")))
        {
            dir = dir.Parent;
        }

        return dir.FullName;
    }
}
