using System.Buffers.Binary;

namespace Dj1.Engine.Recording;

/// <summary>
/// 録音を 48kHz・24bit・ステレオの WAV に書く（詳細設計書 3.6）。1 つのファイルが <see cref="MaxDataBytes"/> に
/// 達したら「名前 (2).wav」「名前 (3).wav」…と次のファイルへ分ける（WAV は 4GB までのため）。
/// 裏の作業から 1 つのスレッドで使う。
/// </summary>
public sealed class MixWavWriter : IDisposable
{
    /// <summary>サンプル周波数</summary>
    public const int SampleRate = 48000;

    /// <summary>チャンネル数</summary>
    public const int ChannelCount = 2;

    /// <summary>1 サンプルのバイト数（24bit）</summary>
    public const int BytesPerSample = 3;

    /// <summary>1 フレーム（L・R）のバイト数</summary>
    public const int BytesPerFrame = ChannelCount * BytesPerSample;

    /// <summary>1 秒のバイト数</summary>
    public const int BytesPerSecond = SampleRate * BytesPerFrame;

    /// <summary>1 ファイルの音のバイト数の既定（約 3 時間 51 分。WAV の上限 4GB より少し手前）</summary>
    public const long DefaultMaxDataBytes = 4_000_000_000L - (4_000_000_000L % BytesPerFrame);

    private const int HeaderBytes = 44;
    private const float FullScale = 8388607f;

    private readonly string _folder;
    private readonly string _baseName;
    private readonly List<string> _files = [];
    private readonly List<long> _fileFrames = [];
    private readonly Func<string, Stream> _open;
    private Stream? _stream;
    private long _dataBytes;
    private byte[] _bytes = [];
    private bool _disposed;

    /// <summary>作成する（最初のファイルを作る）。</summary>
    /// <param name="folder">保存するフォルダ（無ければ作る）</param>
    /// <param name="baseName">ファイル名（拡張子なし）</param>
    /// <param name="maxDataBytes">1 ファイルの音のバイト数の上限（フレームの倍数に切り下げる。1 フレーム未満は 1 フレーム）</param>
    public MixWavWriter(string folder, string baseName, long maxDataBytes = DefaultMaxDataBytes)
        : this(folder, baseName, maxDataBytes, null)
    {
    }

    /// <summary>作成する（ファイルの開き方を差し替える。テスト用）。</summary>
    /// <param name="folder">保存するフォルダ</param>
    /// <param name="baseName">ファイル名（拡張子なし）</param>
    /// <param name="maxDataBytes">1 ファイルの音のバイト数の上限</param>
    /// <param name="open">ファイルを作って開く（null なら FileStream）</param>
    internal MixWavWriter(string folder, string baseName, long maxDataBytes, Func<string, Stream>? open)
    {
        _open = open ?? (path => new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.Read));
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        ArgumentException.ThrowIfNullOrWhiteSpace(baseName);
        _folder = folder;
        _baseName = baseName;
        MaxDataBytes = Math.Max(BytesPerFrame, maxDataBytes - (maxDataBytes % BytesPerFrame));
        Directory.CreateDirectory(folder);
        OpenNext();
    }

    /// <summary>1 ファイルの音のバイト数の上限</summary>
    public long MaxDataBytes { get; }

    /// <summary>書いたファイル（書いた順）</summary>
    public IReadOnlyList<string> Files => _files;

    /// <summary>ファイルごとの長さ（フレーム、<see cref="Files"/> と同じ順）</summary>
    public IReadOnlyList<long> FileFrames => _fileFrames;

    /// <summary>全部で書いた長さ（フレーム）</summary>
    public long TotalFrames { get; private set; }

    /// <summary>n 番目（1 から）のファイルの場所。1 番目は「名前.wav」、2 番目からは「名前 (n).wav」。</summary>
    /// <param name="folder">フォルダ</param>
    /// <param name="baseName">ファイル名（拡張子なし）</param>
    /// <param name="index">番号（1 から）</param>
    public static string FilePath(string folder, string baseName, int index) =>
        Path.Combine(folder, index <= 1 ? $"{baseName}.wav" : $"{baseName} ({index}).wav");

    /// <summary>
    /// 書く。-1〜1 の外は切り詰める。端数の 1 サンプルは捨てる。
    /// </summary>
    /// <param name="samples">L・R が交互に並んだサンプル</param>
    public void Write(ReadOnlySpan<float> samples)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        int frames = samples.Length / ChannelCount;
        int offset = 0;
        while (frames > 0)
        {
            long room = (MaxDataBytes - _dataBytes) / BytesPerFrame;
            if (room == 0)
            {
                CloseCurrent();
                OpenNext();
                continue;
            }

            int count = (int)Math.Min(frames, room);
            WriteFrames(samples.Slice(offset * ChannelCount, count * ChannelCount));
            offset += count;
            frames -= count;
        }
    }

    /// <summary>
    /// 書いた分をファイルへ送る（途中でアプリが落ちても、そこまでの音がファイルに残るように）。
    /// </summary>
    public void Flush()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _stream!.Flush();
    }

    /// <summary>ヘッダーを書き直して閉じる。</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        CloseCurrent();
    }

    private void WriteFrames(ReadOnlySpan<float> samples)
    {
        int length = samples.Length * BytesPerSample;
        if (_bytes.Length < length)
        {
            _bytes = new byte[length];
        }

        for (int i = 0; i < samples.Length; i++)
        {
            float value = float.IsNaN(samples[i]) ? 0f : Math.Clamp(samples[i], -1f, 1f);
            int pcm = (int)MathF.Round(value * FullScale);
            int at = i * BytesPerSample;
            _bytes[at] = (byte)pcm;
            _bytes[at + 1] = (byte)(pcm >> 8);
            _bytes[at + 2] = (byte)(pcm >> 16);
        }

        _stream!.Write(_bytes, 0, length);
        _dataBytes += length;
        long frames = samples.Length / ChannelCount;
        _fileFrames[^1] += frames;
        TotalFrames += frames;
    }

    private void OpenNext()
    {
        string path = FilePath(_folder, _baseName, _files.Count + 1);
        _stream = _open(path);
        _files.Add(path);
        _fileFrames.Add(0);
        _dataBytes = 0;
        _stream.Write(Header(0));
    }

    private void CloseCurrent()
    {
        if (_stream is null)
        {
            return;
        }

        var stream = _stream;
        _stream = null;
        try
        {
            stream.Position = 0;
            stream.Write(Header(_dataBytes));
            stream.Flush();
        }
        finally
        {
            stream.Dispose();
        }
    }

    /// <summary>PCM の WAV ヘッダー（44 バイト）。</summary>
    /// <param name="dataBytes">音のバイト数</param>
    internal static byte[] Header(long dataBytes)
    {
        var header = new byte[HeaderBytes];
        var span = header.AsSpan();
        "RIFF"u8.CopyTo(span);
        BinaryPrimitives.WriteUInt32LittleEndian(span[4..], (uint)(dataBytes + HeaderBytes - 8));
        "WAVE"u8.CopyTo(span[8..]);
        "fmt "u8.CopyTo(span[12..]);
        BinaryPrimitives.WriteInt32LittleEndian(span[16..], 16);
        BinaryPrimitives.WriteInt16LittleEndian(span[20..], 1);
        BinaryPrimitives.WriteInt16LittleEndian(span[22..], ChannelCount);
        BinaryPrimitives.WriteInt32LittleEndian(span[24..], SampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(span[28..], BytesPerSecond);
        BinaryPrimitives.WriteInt16LittleEndian(span[32..], BytesPerFrame);
        BinaryPrimitives.WriteInt16LittleEndian(span[34..], BytesPerSample * 8);
        "data"u8.CopyTo(span[36..]);
        BinaryPrimitives.WriteUInt32LittleEndian(span[40..], (uint)dataBytes);
        return header;
    }
}
