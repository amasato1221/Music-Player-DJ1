namespace Dj1.ViewModels.Library;

/// <summary>
/// ライブラリの画面が使う小さな窓（ファイルの選択・名前の入力・確認）。画面側（Dj1.App）が用意し、テストでは偽物に差し替える。
/// </summary>
public interface ILibraryDialogs
{
    /// <summary>読み込むプレイリスト（.m3u / .m3u8）を選ぶ。やめたら null。</summary>
    Task<string?> PickPlaylistToOpenAsync();

    /// <summary>プレイリストの保存先（.m3u8）を選ぶ。やめたら null。</summary>
    /// <param name="suggestedName">最初に出すファイル名</param>
    Task<string?> PickPlaylistToSaveAsync(string suggestedName);

    /// <summary>名前を入力してもらう。やめたら null。</summary>
    /// <param name="title">窓の題</param>
    /// <param name="initial">最初に入れておく名前</param>
    Task<string?> AskNameAsync(string title, string initial);

    /// <summary>確認する。はいなら true。</summary>
    /// <param name="message">確認の文</param>
    Task<bool> ConfirmAsync(string message);
}
