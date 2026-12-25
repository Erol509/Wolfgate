using System.Numerics;
using Content.Shared._Mono.Radar;
using Content.Server.GameTicking;

using Robust.Shared.Map;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Physics.Components;
using Robust.Shared.Timing;

namespace Content.Server._Mono.Radar;

public sealed partial class RadarBlipSystem
{
    [Dependency] private IGameTiming _wgTiming = default!;

    /// <summary>An enabled blip and where it is this tick.</summary>
    public readonly record struct WGBlip(EntityUid Uid, RadarBlipComponent Blip, TransformComponent Xform, PhysicsComponent Physics, Vector2 Position);

    private static readonly List<WGBlip> WGNoBlips = new();
    private readonly Dictionary<MapId, List<WGBlip>> _wgBlipsByMap = new();
    private readonly List<Vector2> _wgSourcePositions = new();
    private GameTick _wgBlipsTick = GameTick.Zero;

    /// <summary>The enabled blips on a map, walked once a tick however many radars ask.</summary>
    public List<WGBlip> WGBlipsOnMap(MapId map)
    {
        if (_wgBlipsTick != _wgTiming.CurTick)
        {
            _wgBlipsTick = _wgTiming.CurTick;
            foreach (var list in _wgBlipsByMap.Values)
            {
                list.Clear();
            }

            var query = EntityQueryEnumerator<RadarBlipComponent, TransformComponent, PhysicsComponent>();
            while (query.MoveNext(out var uid, out var blip, out var xform, out var physics))
            {
                if (!blip.Enabled)
                    continue;

                if (!_wgBlipsByMap.TryGetValue(xform.MapID, out var list))
                    _wgBlipsByMap[xform.MapID] = list = new List<WGBlip>();

                list.Add(new WGBlip(uid, blip, xform, physics, _xform.GetWorldPosition(xform)));
            }
        }

        return _wgBlipsByMap.GetValueOrDefault(map, WGNoBlips);
    }

    /// <summary>Takes the radar's source positions once, instead of once per blip.</summary>
    private void WGNoteSources(List<EntityUid> sources)
    {
        _wgSourcePositions.Clear();
        foreach (var source in sources)
        {
            _wgSourcePositions.Add(_xform.GetWorldPosition(source));
        }
    }

    private bool WGNearAnySource(Vector2 position, float range)
    {
        var squared = range * range;
        foreach (var source in _wgSourcePositions)
        {
            if ((source - position).LengthSquared() < squared)
                return true;
        }

        return false;
    }

    private static readonly TimeSpan WGRequestWindow = TimeSpan.FromSeconds(3);

    [Dependency] private GameTicker _wgTicker = default!;

    private readonly Dictionary<ICommonSession, TimeSpan> _wgLastRequest = new();
    private readonly List<ICommonSession> _wgStale = new();

    /// <summary>Records that a session is looking at a radar.</summary>
    private void WGNoteRequest(ICommonSession session)
    {
        _wgLastRequest[session] = _wgTiming.CurTime;
    }

    /// <summary>Tells recent radar users a blip is gone; nobody else is drawing it.</summary>
    private void WGSendRemoval(NetEntity blip)
    {
        if (_wgTicker.RunLevel == GameRunLevel.PreRoundLobby || _wgLastRequest.Count == 0)
            return;

        var now = _wgTiming.CurTime;
        var filter = Filter.Empty();
        var any = false;
        _wgStale.Clear();
        foreach (var (session, last) in _wgLastRequest)
        {
            if (now - last > WGRequestWindow || session.Status == SessionStatus.Disconnected)
            {
                _wgStale.Add(session);
                continue;
            }

            filter.AddPlayer(session);
            any = true;
        }

        foreach (var session in _wgStale)
        {
            _wgLastRequest.Remove(session);
        }

        if (any)
            RaiseNetworkEvent(new BlipRemovalEvent(blip), filter);
    }
}
