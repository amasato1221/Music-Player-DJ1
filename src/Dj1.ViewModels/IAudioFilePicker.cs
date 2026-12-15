namespace Dj1.ViewModels;

/// <summary>曲のファイルを選ぶ画面（本物はメイン画面のファイル選択、テストでは偽物）。</summary>
public interface IAudioFilePicker
{
    /// <summary>
    /// 曲のファイルを 1 つ選んでもらう。
    /// </summary>
    /// <param name="title">画面の題名</param>
    /// <returns>選んだファイル。やめたら null</returns>
    Task<string?> PickAudioFileAsync(string title);
}
