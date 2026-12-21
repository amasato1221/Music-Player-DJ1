using MusicSoftware.Core.Settings;
using MusicSoftware.Core.Update;

namespace Dj1.Core.Settings;

/// <summary>デッキの表示数（F-01）。</summary>
public enum DeckCount
{
    /// <summary>2 デッキ</summary>
    Two = 2,

    /// <summary>4 デッキ</summary>
    Four = 4,
}

/// <summary>メイン画面の並び（F-02、画面遷移図 3.1）。</summary>
public enum ScreenLayout
{
    /// <summary>標準</summary>
    Standard,

    /// <summary>波形大</summary>
    Waveform,

    /// <summary>ライブラリ大</summary>
    Library,
}

/// <summary>キーの表記（詳細設計書 4.3）。</summary>
public enum KeyNotation
{
    /// <summary>音名（Am）</summary>
    Name,

    /// <summary>五度圏の番号（8短）</summary>
    Circle,
}

/// <summary>音声出力の設定（設定ファイルの "audio" 節、詳細設計書 9章）。</summary>
public sealed class AudioSettings
{
    /// <summary>マスター出力の装置（null は既定の装置）</summary>
    public string? MasterDeviceId { get; set; }

    /// <summary>ヘッドホン出力の装置（null はなし）</summary>
    public string? CueDeviceId { get; set; }

    /// <summary>バッファ（ミリ秒）</summary>
    public int BufferMs { get; set; } = 10;

    /// <summary>出力の方式（マスター出力にだけ使う。ヘッドホンは常に標準の共有モード）</summary>
    public AudioOutputMode OutputMode { get; set; } = AudioOutputMode.Shared;
}

/// <summary>デッキの設定（"deck" 節）。</summary>
public sealed class DeckSettings
{
    /// <summary>表示するデッキの数</summary>
    public DeckCount Count { get; set; } = DeckCount.Two;

    /// <summary>テンポの範囲（±%）</summary>
    public int TempoRange { get; set; } = 10;

    /// <summary>曲を載せたときのキー固定</summary>
    public bool KeyLockDefault { get; set; } = true;

    /// <summary>キュー・ループを拍に揃える</summary>
    public bool Quantize { get; set; } = true;
}

/// <summary>表示の設定（"display" 節）。</summary>
public sealed class DisplaySettings
{
    /// <summary>画面の並び</summary>
    public ScreenLayout Layout { get; set; } = ScreenLayout.Standard;

    /// <summary>キーの表記</summary>
    public KeyNotation KeyNotation { get; set; } = KeyNotation.Name;
}

/// <summary>解析の設定（"analysis" 節、詳細設計書 4.2・9章）。</summary>
public sealed class AnalysisSettings
{
    /// <summary>BPM の範囲の下限（解析した BPM を倍・半分にしてこの範囲に入れる）</summary>
    public int BpmMin { get; set; } = 70;

    /// <summary>BPM の範囲の上限</summary>
    public int BpmMax { get; set; } = 180;

    /// <summary>演奏中も解析する（オフなら演奏中は解析を待つ）</summary>
    public bool WhilePlaying { get; set; } = true;
}

/// <summary>ライブラリの設定（library 節）。</summary>
public sealed class LibrarySettings
{
    /// <summary>ライブラリのフォルダ（起動時と再読み込みで調べる。F-41）</summary>
    public List<string> Folders { get; set; } = [];

    /// <summary>P1 の書き出し先として登録したフォルダ（「P1 から」の曲になる。L-02、v0.7）</summary>
    public List<string> P1Folders { get; set; } = [];
}

/// <summary>DJ1 の設定一式。</summary>
public sealed class Dj1Settings
{
    /// <summary>音声出力</summary>
    public AudioSettings Audio { get; set; } = new();

    /// <summary>デッキ</summary>
    public DeckSettings Deck { get; set; } = new();

    /// <summary>表示</summary>
    public DisplaySettings Display { get; set; } = new();

    /// <summary>解析</summary>
    public AnalysisSettings Analysis { get; set; } = new();

    /// <summary>ライブラリ</summary>
    public LibrarySettings Library { get; set; } = new();

    /// <summary>全体（更新・不具合の送信・利用上の注意）</summary>
    public GeneralSettings General { get; set; } = new();

    /// <summary>キー割り当て（v1.0）</summary>
    public KeySettings Keys { get; set; } = new();
}

/// <summary>キー割り当ての設定（"keys" 節、F-08・v1.0）。</summary>
public sealed class KeySettings
{
    /// <summary>
    /// 初期値から変えたキーだけ（コマンド ID → "Ctrl+Z|Ctrl+Y"。空文字は「なし」）。
    /// 知らないコマンド ID の値も消さずに持ち回る（P1 の ShortcutBindings と同じ形）。
    /// </summary>
    public Dictionary<string, string> Bindings { get; set; } = [];
}

/// <summary>全体の設定（"general" 節。更新・不具合の送信・利用上の注意の同意）。</summary>
public sealed class GeneralSettings
{
    /// <summary>更新を受け取る系統（既定は安定版）</summary>
    public UpdateChannel UpdateChannel { get; set; } = UpdateChannel.Stable;

    /// <summary>起動時に自動で更新を確認する</summary>
    public bool AutoCheckUpdates { get; set; } = true;

    /// <summary>不具合の情報を作成者へ送る（未回答は null。初回に聞く）</summary>
    public bool? SendCrashReports { get; set; }

    /// <summary>同意した利用上の注意の版（0 はまだ同意していない）</summary>
    public int AcceptedNoticeVersion { get; set; }
}
