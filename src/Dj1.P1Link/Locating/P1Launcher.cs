namespace Dj1.P1Link.Locating;

/// <summary>P1 で開く先。</summary>
public enum P1OpenTarget
{
    /// <summary>プレイヤー（P1 の既定。プレイリスト・音声ファイル）</summary>
    Player,

    /// <summary>録音・エフェクト（ミックス録音の編集、L-04）</summary>
    Recorder,
}

/// <summary>
/// P1 を起動してファイルを渡す（詳細設計書 6.1・6.3、L-04・L-05）。P1 が起動中なら P1 の二重起動の受け渡しで開かれる。
/// P1 の実行ファイルは、Windows は Velopack のインストール先（%LOCALAPPDATA%\MusicSoftwareP1\current\MusicSoftware.exe）、
/// Mac は「アプリケーション」（全体・自分用）の「Music Software P1.app」の中を探す。
/// 引数は P1 の起動引数の決まり（P1 PR #253、R-05・R-06）: プレイヤーはファイルだけ、録音・エフェクトは <c>--mode recorder</c> の後にファイル。
/// Windows は P1 の実行ファイルを直接起動する（起動中なら二重起動の受け渡しで開く）。Mac は P1 の決まりどおり
/// <c>open -a &lt;アプリ&gt; &lt;ファイル&gt; --args --mode recorder</c> で起動する（起動中の P1 には OS の仕組み上 --mode が届かず、プレイヤーで開く）。
/// </summary>
public sealed class P1Launcher
{
    /// <summary>P1 のアプリ ID（Velopack の packId。Windows のインストール先のフォルダ名）</summary>
    public const string PackId = "MusicSoftwareP1";

    /// <summary>Windows の P1 の実行ファイル名</summary>
    public const string WindowsExecutable = "MusicSoftware.exe";

    /// <summary>Mac の P1 のアプリの名前</summary>
    public const string MacAppName = "Music Software P1.app";

    /// <summary>Mac の P1 のアプリの中の実行ファイル名</summary>
    public const string MacExecutable = "MusicSoftware.App.Avalonia";

    /// <summary>モードを指定する引数</summary>
    public const string ModeOption = "--mode";

    /// <summary>録音・エフェクトのモードの名前</summary>
    public const string RecorderMode = "recorder";

    /// <summary>Mac でアプリを起動する OS の命令</summary>
    public const string MacOpenCommand = "/usr/bin/open";

    /// <summary>P1 が見つからないときの理由（P1 の灰色＋理由表示の決まり）</summary>
    public const string NotFoundText = "P1 が見つかりません（P1 をインストールすると使えます）";

    private readonly bool _isWindows;
    private readonly IReadOnlyList<string> _candidates;
    private readonly Func<string, bool> _fileExists;
    private readonly Action<string, IReadOnlyList<string>> _start;

    /// <summary>作成する。</summary>
    /// <param name="isWindows">Windows か（違えば Mac として探す）</param>
    /// <param name="localAppData">Windows のローカルのアプリのデータのフォルダ（%LOCALAPPDATA%）</param>
    /// <param name="userHome">利用者のホームフォルダ（Mac の自分用のアプリケーション）</param>
    /// <param name="start">起動する処理（実行ファイル・引数）。本物は <see cref="System.Diagnostics.Process.Start(System.Diagnostics.ProcessStartInfo)"/></param>
    /// <param name="fileExists">ファイルがあるか（null なら File.Exists）</param>
    public P1Launcher(bool isWindows, string localAppData, string userHome, Action<string, IReadOnlyList<string>> start, Func<string, bool>? fileExists = null)
    {
        ArgumentNullException.ThrowIfNull(localAppData);
        ArgumentNullException.ThrowIfNull(userHome);
        _start = start ?? throw new ArgumentNullException(nameof(start));
        _fileExists = fileExists ?? File.Exists;
        _isWindows = isWindows;
        _candidates = isWindows
            ? [Path.Combine(localAppData, PackId, "current", WindowsExecutable)]
            : [
                Path.Combine("/Applications", MacAppName, "Contents", "MacOS", MacExecutable),
                Path.Combine(userHome, "Applications", MacAppName, "Contents", "MacOS", MacExecutable),
            ];
    }

    /// <summary>探す場所（先に並んだものほど優先する）</summary>
    public IReadOnlyList<string> Candidates => _candidates;

    /// <summary>P1 の実行ファイルを探す（呼ぶたびに調べ直す）。無ければ null。</summary>
    public string? FindExecutable() => _candidates.FirstOrDefault(_fileExists);

    /// <summary>P1 に渡す引数（Windows でそのまま渡すもの）。</summary>
    /// <param name="path">開くファイル</param>
    /// <param name="target">開く先</param>
    public static IReadOnlyList<string> Arguments(string path, P1OpenTarget target) =>
        target == P1OpenTarget.Recorder ? [ModeOption, RecorderMode, path] : [path];

    /// <summary>
    /// P1 でファイルを開く。
    /// </summary>
    /// <param name="path">開くファイル</param>
    /// <param name="target">開く先</param>
    /// <returns>起動できたら true。P1 が見つからなければ false（起動しない）</returns>
    public bool Open(string path, P1OpenTarget target)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        string? executable = FindExecutable();
        if (executable is null)
        {
            return false;
        }

        if (_isWindows)
        {
            _start(executable, Arguments(path, target));
            return true;
        }

        // Mac: 実行ファイルの「…/Music Software P1.app/Contents/MacOS/実行ファイル」から .app までを open -a で開く。
        // 探す場所は Path.Combine で作っているので、同じ形の後ろを外す（GetDirectoryName は Windows で区切りを変えてしまう）
        string suffix = Path.Combine(MacAppName, "Contents", "MacOS", MacExecutable);
        string bundle = executable[..(executable.Length - suffix.Length)] + MacAppName;
        List<string> args = ["-a", bundle, path];
        if (target == P1OpenTarget.Recorder)
        {
            args.AddRange(["--args", ModeOption, RecorderMode]);
        }

        _start(MacOpenCommand, args);
        return true;
    }
}
