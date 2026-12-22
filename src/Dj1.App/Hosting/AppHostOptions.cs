using Dj1.Library;
using Dj1.P1Link.Stems;
using Dj1.ViewModels.P1;
using MusicSoftware.Core.Platform;
using MusicSoftware.Audio.Abstractions;
using Dj1.ViewModels.Library;
using Dj1.Engine.Decks;
using MusicSoftware.Audio.Platform;
using MusicSoftware.Core.Diagnostics;
using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Settings;
using MusicSoftware.Core.Update;

namespace Dj1.App.Hosting;

/// <summary>アプリの組み立て（<see cref="AppHost"/>）に渡すもの。本物は App が作り、テストでは偽物を渡す。</summary>
public sealed class AppHostOptions
{
    /// <summary>マスター用の出力装置</summary>
    public required IAudioOutputDevice MasterDevice { get; init; }

    /// <summary>ヘッドホン用の出力装置</summary>
    public required IAudioOutputDevice CueDevice { get; init; }

    /// <summary>設定ファイル</summary>
    public required ISettingsStore Settings { get; init; }

    /// <summary>ログ</summary>
    public required IAppLogger Logger { get; init; }

    /// <summary>小さな画面</summary>
    public required IAppDialogs Dialogs { get; init; }

    /// <summary>更新の仕組みを作る（引数は「そのときの更新の系統」を読む処理）</summary>
    public required Func<Func<UpdateChannel>, IUpdateClient> CreateUpdateClient { get; init; }

    /// <summary>アプリを終了させる処理（「再起動して更新」・利用上の注意に同意しないとき）</summary>
    public required Action RequestShutdown { get; init; }

    /// <summary>デッキの曲の読み込み（省略時は WAV・AIFF だけ。本物は OS の読み込みを使う）</summary>
    public ITrackDecoder? TrackDecoder { get; init; }

    /// <summary>時刻</summary>
    public TimeProvider Time { get; init; } = TimeProvider.System;

    /// <summary>不具合の報告の窓口（同意・伏せ字は窓口側で行う）</summary>
    public IProblemReporter Problems { get; init; } = NullProblemReporter.Instance;

    /// <summary>前回までの異常終了（実行中の印が残っていたもの）</summary>
    public IReadOnlyList<RunMarker> PreviousAbnormalExits { get; init; } = [];

    /// <summary>その日のログを読む（なければ null）</summary>
    public Func<DateOnly, string?> ReadLog { get; init; } = _ => null;

    /// <summary>今回の起動の時刻</summary>
    public DateTime StartedLocal { get; init; }

    /// <summary>アプリの版数</summary>
    public string AppVersion { get; init; } = "0.0.0";

    /// <summary>ログの場所（ヘルプに出す）</summary>
    public string LogFolder { get; init; } = string.Empty;

    /// <summary>画面のスレッドで処理する（更新の知らせは裏のスレッドから来るため）</summary>
    public Action<Action> Post { get; init; } = action => action();

    /// <summary>裏で処理する（異常終了の報告の送信）</summary>
    public Func<Action, Task> RunInBackground { get; init; } = Task.Run;

    /// <summary>ライブラリ（null ならライブラリの画面は出さない）</summary>
    public MusicLibrary? Library { get; init; }

    /// <summary>ライブラリの小さな窓（null ならライブラリの画面は出さない）</summary>
    public ILibraryDialogs? LibraryDialogs { get; init; }

    /// <summary>ライブラリのフォルダを選ぶ窓を出す処理（null なら設定画面にライブラリのページを出さない）</summary>
    public Func<Task<string?>>? PickLibraryFolder { get; init; }

    /// <summary>解析のために曲を開く処理（null なら解析しない。本物は OS の読み込みを使う）</summary>
    public Func<string, IAudioDecoder>? OpenForAnalysis { get; init; }

    /// <summary>解析の結果の保存先（analysis フォルダ。null なら解析しない）</summary>
    public string? AnalysisFolder { get; init; }

    /// <summary>P1 の保存場所（P1 連携 v0.7。null なら P1 連携・パートの準備を使わない）</summary>
    public AppPaths? P1Paths { get; init; }

    /// <summary>DJ1 のパートを置くフォルダ（Dj1Paths.Stems）</summary>
    public string? StemsFolder { get; init; }

    /// <summary>DJ1 の AI モデルのフォルダ（P1 が取得済みなら P1 のフォルダを使う）</summary>
    public string? ModelFolder { get; init; }

    /// <summary>パートを作る部品を作る処理（引数はモデルのフォルダ。null ならパートの準備を使わない）</summary>
    public Func<string, IStemSeparator>? CreateStemSeparator { get; init; }

    /// <summary>「P1 から取り込み」の窓のファイル・フォルダの選択</summary>
    public IP1ImportDialogs? P1ImportDialogs { get; init; }

    /// <summary>ミックス録音の保存先の既定（ミュージック\DJ1 録音。null なら録音ボタンを出さない。v1.0）</summary>
    public string? RecordingFolder { get; init; }

    /// <summary>録音の保存先を選ぶ窓を出す処理（null なら保存先を変えられない）</summary>
    public Func<Task<string?>>? PickRecordingFolder { get; init; }

    /// <summary>P1 を起動する部品（録音・プレイリストを P1 で開く、L-04・L-05。null なら使わない）</summary>
    public Dj1.P1Link.Locating.P1Launcher? P1Launcher { get; init; }

    /// <summary>「P1 で開く」で書き出すプレイリストの置き場所（null なら一時フォルダ）</summary>
    public string? P1PlaylistFolder { get; init; }

    /// <summary>アプリのフォルダ（説明書の PDF＝Manual/UserManual.pdf を探す。v1.0）</summary>
    public string AppDirectory { get; init; } = AppContext.BaseDirectory;

    /// <summary>ファイルを OS の既定のアプリで開く処理（説明書の PDF。null ならヘルプの「説明書（PDF）」を押せない）</summary>
    public Action<string>? OpenFile { get; init; }

    /// <summary>ファイルがあるか（説明書の PDF。テストで差し替える）</summary>
    public Func<string, bool> FileExists { get; init; } = File.Exists;
}
