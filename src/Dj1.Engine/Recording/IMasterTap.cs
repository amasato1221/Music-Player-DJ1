namespace Dj1.Engine.Recording;

/// <summary>
/// マスターの音（リミッターの後）を受け取る口（詳細設計書 3.6）。ミキサーの音声スレッドから呼ばれるので、
/// 受け取る側はファイルの書き込み・メモリの確保・ログ出力をしない。
/// </summary>
public interface IMasterTap
{
    /// <summary>マスターの音を受け取る（音声スレッド）。</summary>
    /// <param name="samples">L・R が交互に並んだ 48kHz のサンプル</param>
    void Write(ReadOnlySpan<float> samples);
}
