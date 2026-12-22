using MusicSoftware.Core.Settings;

namespace Dj1.Core.Settings;

/// <summary>
/// DJ1 の設定の読み書き。中身は P1 の設定ファイルの仕組み（節ごとの JSON）をそのまま使う。
/// </summary>
public sealed class Dj1SettingsService
{
    /// <summary>音声出力の節の名前</summary>
    public const string AudioSection = "audio";

    /// <summary>デッキの節の名前</summary>
    public const string DeckSection = "deck";

    /// <summary>表示の節の名前</summary>
    public const string DisplaySection = "display";

    /// <summary>ライブラリの節の名前</summary>
    public const string LibrarySection = "library";

    /// <summary>解析の節の名前</summary>
    public const string AnalysisSection = "analysis";

    /// <summary>全体の節の名前</summary>
    public const string GeneralSection = "general";

    /// <summary>キー割り当ての節の名前</summary>
    public const string KeysSection = "keys";

    private readonly ISettingsStore _store;

    /// <summary>作成する。</summary>
    /// <param name="store">設定ファイル</param>
    public Dj1SettingsService(ISettingsStore store)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
    }

    /// <summary>読み込む（範囲外の値は初期値に直す）。</summary>
    public Dj1Settings Load() => SettingsRules.Normalize(new Dj1Settings
    {
        Audio = _store.Load<AudioSettings>(AudioSection),
        Deck = _store.Load<DeckSettings>(DeckSection),
        Display = _store.Load<DisplaySettings>(DisplaySection),
        Library = _store.Load<LibrarySettings>(LibrarySection),
        Analysis = _store.Load<AnalysisSettings>(AnalysisSection),
        General = _store.Load<GeneralSettings>(GeneralSection),
        Keys = _store.Load<KeySettings>(KeysSection),
    });

    /// <summary>保存する（範囲外の値は直してから保存する）。</summary>
    /// <param name="settings">設定</param>
    public void Save(Dj1Settings settings)
    {
        var s = SettingsRules.Normalize(settings);
        _store.Save(AudioSection, s.Audio);
        _store.Save(DeckSection, s.Deck);
        _store.Save(DisplaySection, s.Display);
        _store.Save(LibrarySection, s.Library);
        _store.Save(AnalysisSection, s.Analysis);
        _store.Save(GeneralSection, s.General);
        _store.Save(KeysSection, s.Keys);
        _store.Flush();
    }
}
