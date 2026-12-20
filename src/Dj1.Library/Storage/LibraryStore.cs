using System.Text.Encodings.Web;
using System.Text.Json;
using Dj1.Core.Logging;
using MusicSoftware.Core.Logging;

namespace Dj1.Library.Storage;

/// <summary>ライブラリの JSON ファイル 1 つ分の中身（版数＋項目）。</summary>
/// <typeparam name="T">項目の型</typeparam>
public sealed class LibraryFile<T>
{
    /// <summary>ファイルの版数</summary>
    public int Version { get; set; }

    /// <summary>項目</summary>
    public List<T>? Items { get; set; }
}

/// <summary>
/// ライブラリの JSON ファイルの読み書き（詳細設計書 5.1。2026-12-15 本人決定で SQLite ではなくローカルの JSON）。
/// 書き込みは一時ファイルに書いてから置き換え、途中で落ちても前の中身が残るようにする。
/// 読めないファイルは上書きしない（壊れた中身は .broken に移してから空で始める）。
/// </summary>
public sealed class LibraryStore
{
    /// <summary>今の版数</summary>
    public const int CurrentVersion = 1;

    /// <summary>曲のファイル名</summary>
    public const string TracksFile = "tracks.json";

    /// <summary>プレイリストのファイル名</summary>
    public const string PlaylistsFile = "playlists.json";

    /// <summary>履歴のファイル名</summary>
    public const string HistoryFile = "history.json";

    /// <summary>キュー点のファイル名</summary>
    public const string CuesFile = "cues.json";

    /// <summary>パートの組のファイル名（v0.7）</summary>
    public const string StemsFile = "stems.json";

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        // 日本語の曲名をそのまま読めるように書く
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly IAppLogger _logger;
    private readonly HashSet<string> _unreadable = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _lock = new();

    /// <summary>作成する。</summary>
    /// <param name="folder">ライブラリのフォルダ（Dj1Paths.Library）</param>
    /// <param name="logger">ログ（頭に【DJ1】を付ける）</param>
    public LibraryStore(string folder, IAppLogger logger)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        ArgumentNullException.ThrowIfNull(logger);
        Folder = folder;
        _logger = logger is TaggedLogger ? logger : new TaggedLogger(logger);
    }

    /// <summary>ライブラリのフォルダ</summary>
    public string Folder { get; }

    /// <summary>ジャケット画像のフォルダ</summary>
    public string ArtworkFolder => Path.Combine(Folder, "artwork");

    /// <summary>
    /// 読み込む。ファイルがなければ空。壊れていれば .broken に移して空。読めなければ空で、そのファイルへの保存を止める。
    /// 版数が今と違えば .bak を作る（版 1 より前・後の移行はまだないので中身はそのまま使う）。
    /// </summary>
    /// <typeparam name="T">項目の型</typeparam>
    /// <param name="fileName">ファイル名（例 tracks.json）</param>
    public List<T> Load<T>(string fileName)
    {
        string path = Path.Combine(Folder, fileName);
        lock (_lock)
        {
            if (!File.Exists(path))
            {
                return [];
            }

            LibraryFile<T>? file;
            try
            {
                file = JsonSerializer.Deserialize<LibraryFile<T>>(File.ReadAllText(path), Options);
            }
            catch (JsonException ex)
            {
                KeepBroken(path, ex);
                return [];
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // 中身が残っているかもしれないので、上書きしないようにする
                _unreadable.Add(fileName);
                _logger.Error($"ライブラリのファイルを読めません（保存を止めます）: {fileName}", ex);
                return [];
            }

            if (file is null)
            {
                KeepBroken(path, null);
                return [];
            }

            if (file.Version != CurrentVersion)
            {
                Backup(path, file.Version);
            }

            return file.Items ?? [];
        }
    }

    /// <summary>
    /// 保存する（一時ファイルに書いてから置き換える）。失敗したらログに残して false。
    /// </summary>
    /// <typeparam name="T">項目の型</typeparam>
    /// <param name="fileName">ファイル名</param>
    /// <param name="items">項目</param>
    public bool Save<T>(string fileName, IEnumerable<T> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        string path = Path.Combine(Folder, fileName);
        string temp = path + ".tmp";
        lock (_lock)
        {
            if (_unreadable.Contains(fileName))
            {
                _logger.Warn($"読めなかったライブラリのファイルは上書きしません: {fileName}");
                return false;
            }

            try
            {
                Directory.CreateDirectory(Folder);
                var file = new LibraryFile<T> { Version = CurrentVersion, Items = [.. items] };
                File.WriteAllText(temp, JsonSerializer.Serialize(file, Options));
                File.Move(temp, path, overwrite: true);
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.Error($"ライブラリのファイルを保存できません: {fileName}", ex);
                TryDelete(temp);
                return false;
            }
        }
    }

    /// <summary>
    /// ジャケット画像を保存し、ファイル名を返す（失敗したら null）。
    /// </summary>
    /// <param name="trackId">曲の ID</param>
    /// <param name="data">画像のデータ</param>
    /// <param name="mimeType">画像の種類（image/png なら .png、ほかは .jpg）</param>
    public string? SaveArtwork(string trackId, byte[] data, string? mimeType)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(trackId);
        ArgumentNullException.ThrowIfNull(data);
        string ext = string.Equals(mimeType, "image/png", StringComparison.OrdinalIgnoreCase) ? ".png" : ".jpg";
        string name = trackId + ext;
        try
        {
            Directory.CreateDirectory(ArtworkFolder);
            File.WriteAllBytes(Path.Combine(ArtworkFolder, name), data);
            return name;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Warn($"ジャケット画像を保存できません: {name}", ex);
            return null;
        }
    }

    /// <summary>ジャケット画像の場所（ファイル名が null なら null）。</summary>
    /// <param name="fileName">ファイル名</param>
    public string? ArtworkPath(string? fileName) => fileName is null ? null : Path.Combine(ArtworkFolder, fileName);

    /// <summary>ジャケット画像を消す（なければ何もしない）。</summary>
    /// <param name="fileName">ファイル名</param>
    public void DeleteArtwork(string? fileName)
    {
        if (fileName is not null)
        {
            TryDelete(Path.Combine(ArtworkFolder, fileName));
        }
    }

    private void KeepBroken(string path, Exception? ex)
    {
        string broken = path + ".broken";
        try
        {
            File.Move(path, broken, overwrite: true);
            _logger.Warn($"ライブラリのファイルが壊れていたので {Path.GetFileName(broken)} に移して空で始めます", ex);
        }
        catch (Exception moveError) when (moveError is IOException or UnauthorizedAccessException)
        {
            _unreadable.Add(Path.GetFileName(path));
            _logger.Error($"壊れたライブラリのファイルを移せません（保存を止めます）: {Path.GetFileName(path)}", moveError);
        }
    }

    private void Backup(string path, int version)
    {
        string bak = $"{path}.v{version}.bak";
        try
        {
            File.Copy(path, bak, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Warn($"ライブラリのファイルの控えを作れません: {Path.GetFileName(bak)}", ex);
        }

        if (version > CurrentVersion)
        {
            _logger.Warn($"新しい版（{version}）のライブラリのファイルです。分かる項目だけ使います: {Path.GetFileName(path)}");
        }
        else
        {
            _logger.Info($"ライブラリのファイルを版 {version} から {CurrentVersion} へ移します: {Path.GetFileName(path)}");
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 消せなくても次の保存で上書きされるので無視する
        }
    }
}
