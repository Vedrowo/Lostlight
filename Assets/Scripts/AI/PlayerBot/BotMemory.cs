using System.Collections.Generic;
using UnityEngine;

// What the player bot remembers (stage 6a, D47, Documentation/STAGE6_PLAN.md 3.2). Filled only from its senses
// (BotSenses), never from the true game state. Plain C#, so it is tested in EditMode.
public class BotMemory
{
    public enum SpotState
    {
        Unknown,      // a possible candle spot (map knowledge, D47) not checked yet
        Hinted,       // a lit guide lamp was seen near it: worth checking
        CandleSeen,   // a candle was seen there
        Empty         // seen with no candle (not in this run, or picked up)
    }

    public class CandleSpot
    {
        public Vector3 Position;
        public SpotState State;
        public float ChangedAt = float.NegativeInfinity;
    }

    public readonly List<CandleSpot> Spots = new List<CandleSpot>();

    // The Stalker, as last sensed.
    public bool StalkerInView { get; private set; }
    public Vector3 StalkerSeenPosition { get; private set; }
    public float StalkerSeenAt { get; private set; } = float.NegativeInfinity;
    public Vector3 StalkerHeardPosition { get; private set; }
    public float StalkerHeardAt { get; private set; } = float.NegativeInfinity;
    public string StalkerHeardKind { get; private set; } = "";
    public float StalkerHeardDistance { get; private set; }

    // Zones the bot has been in, with the last time.
    public readonly Dictionary<string, float> ZoneVisitedAt = new Dictionary<string, float>();

    // A new episode: the possible candle spots (static map knowledge), nothing else.
    public void Reset(IEnumerable<Vector3> candleSpots)
    {
        Spots.Clear();
        if (candleSpots != null)
            foreach (var p in candleSpots) Spots.Add(new CandleSpot { Position = p, State = SpotState.Unknown });
        StalkerInView = false;
        StalkerSeenAt = StalkerHeardAt = float.NegativeInfinity;
        StalkerSeenPosition = StalkerHeardPosition = Vector3.zero;
        StalkerHeardKind = "";
        StalkerHeardDistance = 0f;
        ZoneVisitedAt.Clear();
    }

    public void SetStalkerInView(bool inView, Vector3 position, float now)
    {
        StalkerInView = inView;
        if (!inView) return;
        StalkerSeenPosition = position;
        StalkerSeenAt = now;
    }

    public void HeardStalker(Vector3 position, string kind, float distance, float now)
    {
        StalkerHeardPosition = position;
        StalkerHeardAt = now;
        StalkerHeardKind = kind ?? "";
        StalkerHeardDistance = distance;
    }

    public float SinceSeen(float now) => now - StalkerSeenAt;
    public float SinceHeard(float now) => now - StalkerHeardAt;

    // The Stalker's most recent sensed position, seen or heard, and how old it is; false if never sensed.
    public bool LastStalkerPosition(float now, out Vector3 position, out float age)
    {
        position = default;
        age = float.PositiveInfinity;
        if (float.IsNegativeInfinity(StalkerSeenAt) && float.IsNegativeInfinity(StalkerHeardAt)) return false;
        if (StalkerSeenAt >= StalkerHeardAt) { position = StalkerSeenPosition; age = now - StalkerSeenAt; }
        else { position = StalkerHeardPosition; age = now - StalkerHeardAt; }
        return true;
    }

    public void SawCandleAt(int spot, float now) => SetSpot(spot, SpotState.CandleSeen, now);

    // Seen with nothing there: whatever was believed before, there is no candle now.
    public void SawSpotEmpty(int spot, float now) => SetSpot(spot, SpotState.Empty, now);

    // A lit lamp near an unchecked spot makes it worth checking; it changes nothing already seen.
    public void SawLampNear(int spot, float now)
    {
        if (spot < 0 || spot >= Spots.Count || Spots[spot].State != SpotState.Unknown) return;
        SetSpot(spot, SpotState.Hinted, now);
    }

    void SetSpot(int spot, SpotState state, float now)
    {
        if (spot < 0 || spot >= Spots.Count || Spots[spot].State == state) return;
        Spots[spot].State = state;
        Spots[spot].ChangedAt = now;
    }

    // The spot nearest to `point` within `maxDistance` (flat), or -1.
    public int NearestSpot(Vector3 point, float maxDistance)
    {
        int best = -1;
        float bestDistance = maxDistance;
        for (int i = 0; i < Spots.Count; i++)
        {
            Vector3 d = Spots[i].Position - point;
            d.y = 0f;
            float m = d.magnitude;
            if (m <= bestDistance) { best = i; bestDistance = m; }
        }
        return best;
    }

    public int CountSpots(SpotState state)
    {
        int n = 0;
        foreach (var s in Spots) if (s.State == state) n++;
        return n;
    }

    public void Visited(string zone, float now)
    {
        if (string.IsNullOrEmpty(zone) || zone == "none") return;
        ZoneVisitedAt[zone] = now;
    }
}
