using System.Collections.Generic;
using UnityEngine;

// What the player bot remembers (stage 6a, D47, Documentation/STAGE6_PLAN.md 3.2; reworked 2026-12-06, D48). Filled
// only from its senses (BotSenses), never from the true game state. A first-time player: it starts knowing nothing
// about where the candles, the lamps, the circle or the truck are, and remembers each once it has seen it. Plain C#,
// so it is tested in EditMode.
public class BotMemory
{
    // A candle it has seen, where it saw it.
    public class SeenCandle
    {
        public int Id;               // the senses' index of the candle object
        public Vector3 Position;
        public bool Gone;            // looked again and it was not there (picked up)
        public float SeenAt;
    }

    // A lit lamp it has seen.
    public class SeenLamp
    {
        public int Id;
        public Vector3 Position;     // the light
        public bool Reached;         // it has been under it
        public float SeenAt;
    }

    // A hiding spot (bush) it has seen (6c).
    public class SeenHidingSpot
    {
        public int Id;               // index in HidingSpotRegistry order at the time
        public string Name;
        public Vector3 Centre;       // the footprint's centre on the ground
        public Bounds Footprint;
        public float SeenAt;
    }

    // A landmark (bridge, tunnel, building...) it has seen (Landmark; owner, 2026-12-06).
    public class SeenLandmark
    {
        public int Id;               // index in LandmarkRegistry order
        public string Name;
        public string Kind;
        public Vector3 Position;     // the ground below it (where to go)
        public Vector3 SightPoint;   // what it looks at
        public bool Crossed;         // bridge or tunnel: go through to the far side
        public bool HasPartner;      // a tunnel's other mouth, known from this one
        public Vector3 PartnerPosition;
        public bool HasAxis;         // a lone bridge or tunnel landmark: crossed along this flat line
        public Vector3 Axis;
        public int Stage;            // crossings: 0 going to it, 1 crossing to FarSide
        public Vector3 FarSide;
        public bool Visited;
        public float SeenAt;
        public bool Lit;             // a light that stays on (Landmark.lit), seen as a light
    }

    public readonly List<SeenCandle> Candles = new List<SeenCandle>();
    public readonly List<SeenLandmark> Landmarks = new List<SeenLandmark>();
    public readonly List<SeenHidingSpot> HidingSpots = new List<SeenHidingSpot>();
    public readonly List<SeenLamp> Lamps = new List<SeenLamp>();

    // The circle and the truck, once seen.
    public bool RitualSeen { get; private set; }
    public Vector3 RitualPosition { get; private set; }
    public int RitualSlots { get; private set; }
    public bool TruckSeen { get; private set; }
    // A big shape glimpsed in the dark and not yet made out (the truck, before it is seen): where and when.
    public bool HasGlimpse { get; private set; }
    public Vector3 GlimpsePosition { get; private set; }
    public float GlimpseAt { get; private set; }
    public Vector3 TruckPosition { get; private set; }

    // Where it has looked (null until the map is known).
    public BotExploreMap Explored { get; private set; }

    // The Stalker, as last sensed.
    public bool StalkerInView { get; private set; }
    // Its movement between the last two sightings less than a second apart (m/s, flat), else zero (6c).
    public Vector3 StalkerSeenVelocity { get; private set; }
    public Vector3 StalkerSeenPosition { get; private set; }
    public float StalkerSeenAt { get; private set; } = float.NegativeInfinity;
    public Vector3 StalkerHeardPosition { get; private set; }
    public float StalkerHeardAt { get; private set; } = float.NegativeInfinity;
    public string StalkerHeardKind { get; private set; } = "";
    public float StalkerHeardDistance { get; private set; }

    // Zones the bot has been in, with the last time.
    public readonly Dictionary<string, float> ZoneVisitedAt = new Dictionary<string, float>();

    // A new episode: nothing seen yet; `explored` is the play area with nothing covered (may be null).
    public void Reset(BotExploreMap explored)
    {
        Candles.Clear();
        Lamps.Clear();
        HidingSpots.Clear();
        Landmarks.Clear();
        StalkerSeenVelocity = Vector3.zero;
        RitualSeen = TruckSeen = HasGlimpse = false;
        RitualPosition = TruckPosition = Vector3.zero;
        RitualSlots = 0;
        Explored = explored;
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
        float dt = now - StalkerSeenAt;
        if (dt > 0.01f && dt <= 1f)
        {
            Vector3 v = (position - StalkerSeenPosition) / dt;
            v.y = 0f;
            StalkerSeenVelocity = v;
        }
        else if (dt > 1f) StalkerSeenVelocity = Vector3.zero;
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

    // A candle in view. Returns true when it is new to the bot.
    public bool SawCandle(int id, Vector3 position, float now)
    {
        var c = FindCandle(id);
        if (c != null)
        {
            bool back = c.Gone;
            c.Position = position;
            c.Gone = false;
            c.SeenAt = now;
            return back;
        }
        Candles.Add(new SeenCandle { Id = id, Position = position, SeenAt = now });
        return true;
    }

    // Looked where a remembered candle stood and it is not there. Returns true when that is news.
    public bool CandleGone(int id)
    {
        var c = FindCandle(id);
        if (c == null || c.Gone) return false;
        c.Gone = true;
        return true;
    }

    public SeenCandle FindCandle(int id)
    {
        foreach (var c in Candles) if (c.Id == id) return c;
        return null;
    }

    public int CandlesKnown()
    {
        int n = 0;
        foreach (var c in Candles) if (!c.Gone) n++;
        return n;
    }

    // A lit lamp in view. Returns true when it is new.
    public bool SawLamp(int id, Vector3 position, float now)
    {
        foreach (var l in Lamps)
            if (l.Id == id) { l.SeenAt = now; return false; }
        Lamps.Add(new SeenLamp { Id = id, Position = position, SeenAt = now });
        return true;
    }

    // Close under every lamp within `range` (flat): reached. Returns true when one was reached now.
    public bool ReachLamps(Vector3 position, float range)
    {
        bool any = false;
        foreach (var l in Lamps)
        {
            if (l.Reached) continue;
            Vector3 d = l.Position - position;
            d.y = 0f;
            if (d.magnitude <= range) { l.Reached = true; any = true; }
        }
        return any;
    }

    public void GiveUpLamp(int id)
    {
        foreach (var l in Lamps) if (l.Id == id) l.Reached = true;
    }

    public List<Vector3> LampsReached(List<Vector3> result)
    {
        result.Clear();
        foreach (var l in Lamps) if (l.Reached) result.Add(l.Position);
        return result;
    }

    // A hiding spot in view. Returns true when it is new.
    public bool SawHidingSpot(int id, string name, Bounds footprint, float now)
    {
        foreach (var h in HidingSpots)
            if (h.Id == id) { h.SeenAt = now; return false; }
        HidingSpots.Add(new SeenHidingSpot
        {
            Id = id, Name = name, Footprint = footprint, SeenAt = now,
            Centre = new Vector3(footprint.center.x, footprint.min.y, footprint.center.z)
        });
        return true;
    }

    // A landmark in view. Returns true when it is new. `crossed`: a bridge or tunnel, gone through; else passed by.
    public bool SawLandmark(int id, string name, string kind, Vector3 position, float now, Vector3? sightPoint = null,
                            bool crossed = false, Vector3? partner = null, Vector3? axis = null, bool lit = false)
    {
        foreach (var l in Landmarks)
            if (l.Id == id) { l.SeenAt = now; return false; }
        Landmarks.Add(new SeenLandmark
        {
            Id = id, Name = name, Kind = kind, Position = position, SightPoint = sightPoint ?? position, SeenAt = now,
            Crossed = crossed, HasPartner = partner.HasValue, PartnerPosition = partner ?? default,
            HasAxis = axis.HasValue && Flat(axis.Value) > 0.1f, Axis = axis.HasValue ? FlatDir(axis.Value) : default,
            Lit = lit
        });
        return true;
    }

    // Updates visits from where the bot is. A landmark passed by is visited within `passRange`. A crossing is
    // entered within `crossReach` (its far side then set: the partner, else `crossDistance` on along its axis in the
    // direction of `heading`, else along `heading`; owner 2026-12-06: the bot came at the bridge at an angle and
    // its heading led off the side of the deck) and
    // visited within `crossReach` of the far side; a tunnel's other mouth is visited with it. Returns how many
    // were visited now.
    public int VisitLandmarks(Vector3 position, Vector3 heading, float passRange, float crossReach, float crossDistance)
    {
        int n = 0;
        foreach (var l in Landmarks)
        {
            if (l.Visited) continue;
            if (!l.Crossed)
            {
                // With a visit point away from the landmark it has to get there (BotObjectives walks to within 3 m).
                float reach = Flat(l.SightPoint - l.Position) > 5f ? 4f : passRange;
                if (Flat(l.Position - position) <= reach) { l.Visited = true; n++; }
                continue;
            }
            if (l.Stage == 0 && Flat(l.Position - position) <= crossReach)
            {
                l.Stage = 1;
                Vector3 h = heading; h.y = 0f;
                if (h.sqrMagnitude < 0.01f) { h = l.Position - position; h.y = 0f; }
                if (l.HasAxis) h = Vector3.Dot(h, l.Axis) < 0f ? -l.Axis : l.Axis;
                l.FarSide = l.HasPartner ? l.PartnerPosition : l.Position + (h.sqrMagnitude > 0.01f ? h.normalized : Vector3.forward) * crossDistance;
            }
            if (l.Stage == 1 && Flat(l.FarSide - position) <= crossReach)
            {
                l.Visited = true;
                n++;
                foreach (var other in Landmarks)   // the other mouth of the same tunnel: been through it
                    if (other != l && other.Crossed && Flat(other.Position - l.FarSide) <= crossReach) other.Visited = true;
            }
        }
        return n;
    }

    static float Flat(Vector3 v) { v.y = 0f; return v.magnitude; }
    static Vector3 FlatDir(Vector3 v) { v.y = 0f; return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.zero; }

    public void GiveUpLandmark(int id)
    {
        foreach (var l in Landmarks) if (l.Id == id) l.Visited = true;
    }

    public bool SawRitual(Vector3 position, int slots)
    {
        bool news = !RitualSeen;
        RitualSeen = true;
        RitualPosition = position;
        RitualSlots = slots;
        return news;
    }

    // Something big made out as a shape in the dark. Returns true when it is new.
    public bool Glimpsed(Vector3 position, float now)
    {
        bool news = !HasGlimpse;
        HasGlimpse = true;
        GlimpsePosition = position;
        GlimpseAt = now;
        return news;
    }

    public bool SawTruck(Vector3 position)
    {
        HasGlimpse = false;
        bool news = !TruckSeen;
        TruckSeen = true;
        TruckPosition = position;
        return news;
    }

    public void Visited(string zone, float now)
    {
        if (string.IsNullOrEmpty(zone) || zone == "none") return;
        ZoneVisitedAt[zone] = now;
    }
}
