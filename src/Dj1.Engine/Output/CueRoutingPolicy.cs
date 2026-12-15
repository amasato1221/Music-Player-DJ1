using MusicSoftware.Audio.Abstractions;

namespace Dj1.Engine.Output;

/// <summary>ヘッドホン出力（試聴）を鳴らすかどうかの判定結果。</summary>
/// <param name="Enabled">鳴らすか</param>
/// <param name="DeviceId">鳴らす装置（鳴らさないときは null）</param>
/// <param name="Reason">鳴らさない理由（「なし」を選んだときは null）</param>
public sealed record CueRoute(bool Enabled, string? DeviceId, string? Reason)
{
    /// <summary>ヘッドホン出力を「なし」にしたとき</summary>
    public static CueRoute None { get; } = new(false, null, null);
}

/// <summary>
/// ヘッドホン出力の装置の決まり（詳細設計書 3.4・9章、設定画面の注意書き）。
/// マスターと同じ装置は選べない（同じ装置に 2 つの音を出すと試聴とマスターが混ざるため）。
/// </summary>
public static class CueRoutingPolicy
{
    /// <summary>装置が見つからないときの理由</summary>
    public const string NotFoundReason = "ヘッドホン出力の装置が見つかりません。設定で選び直してください。";

    /// <summary>マスターと同じ装置のときの理由</summary>
    public const string SameAsMasterReason = "ヘッドホン出力にマスターと同じ装置は選べません。別の装置を選んでください。";

    /// <summary>
    /// ヘッドホン出力を鳴らすか決める。
    /// </summary>
    /// <param name="masterDeviceId">マスター出力の装置（null は既定の装置）</param>
    /// <param name="cueDeviceId">ヘッドホン出力の装置（null はなし）</param>
    /// <param name="devices">今ある出力装置</param>
    public static CueRoute Resolve(string? masterDeviceId, string? cueDeviceId, IReadOnlyList<AudioDeviceInfo> devices)
    {
        ArgumentNullException.ThrowIfNull(devices);
        if (cueDeviceId is null)
        {
            return CueRoute.None;
        }

        var cue = devices.FirstOrDefault(d => d.Id == cueDeviceId);
        if (cue is null)
        {
            return new CueRoute(false, null, NotFoundReason);
        }

        // マスターが「既定の装置」のときは、既定の装置と同じかで比べる
        bool sameAsMaster = masterDeviceId == cue.Id || (masterDeviceId is null && cue.IsDefault);
        return sameAsMaster
            ? new CueRoute(false, null, SameAsMasterReason)
            : new CueRoute(true, cue.Id, null);
    }
}
