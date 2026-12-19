namespace Dj1.ViewModels.P1;

/// <summary>「P1 から取り込み」の窓が使うファイル・フォルダの選択（画面側が用意し、テストでは偽物に差し替える）。</summary>
public interface IP1ImportDialogs
{
    /// <summary>P1 のプレイリスト（.m3u8 / .m3u）を選ぶ。やめたら null。</summary>
    Task<string?> PickPlaylistAsync();

    /// <summary>フォルダを選ぶ。やめたら null。</summary>
    /// <param name="title">窓の題</param>
    Task<string?> PickFolderAsync(string title);
}
