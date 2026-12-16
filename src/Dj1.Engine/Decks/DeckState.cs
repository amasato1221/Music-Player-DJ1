namespace Dj1.Engine.Decks;

/// <summary>デッキの状態（詳細設計書 3.2）。</summary>
public enum DeckState
{
    /// <summary>曲なし</summary>
    Empty,

    /// <summary>曲を先読み中（裏の作業）</summary>
    Loading,

    /// <summary>停止中</summary>
    Paused,

    /// <summary>再生中</summary>
    Playing,

    /// <summary>CUE を押している間だけ再生している</summary>
    CuePreview,
}
