using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// Where the player bot has already looked (stage 6b rework, owner 2026-12-06): the play area cut into square
// cells, each marked covered once the bot has been near it or has had a clear look at it. A first-time player knows
// none of the candle spots; they walk around until they see something, and avoid going back over ground they have
// already seen. The bot explores the same way: it walks to uncovered ground, preferring what is near and ahead.
//
// The cells are the walkable ground (the Humanoid NavMesh) inside the map's zones, reachable from where the bot
// starts: the shape of the land a person sees, not where anything is. Plain C# apart from Build, so it is tested in
// EditMode with hand-made cells.
public class BotExploreMap
{
    // PROPOSED values.
    public float CellSize { get; }
    public float nearCover = 6f;          // cells this close are covered whatever the view
    public float lookCover = 30f;         // and cells seen clearly up to this far (a candle is small), unless the
                                          // caller gives the range it sees now (BotSenses: up to lookCoverMax)
    public float lookCoverMax = 80f;      // the farthest a look covers ground (owner, 2026-12-08)
    public float turnWeight = 1f;         // a cell straight behind counts as this much farther (x its distance)
    public float clusterBonus = 3f;       // metres closer per uncovered neighbour (open ground is worth more)
    public float climbWeight = 4f;        // metres farther per metre the cell is above the bot (people keep off the
                                          // hills unless something draws them up; owner, 2026-12-06)
    public float lampSearchRadius = 40f;  // around a lamp it reached, ground counts as much closer
    public float lampBonus = 60f;
    public float wideRadius = 30f;        // wide search: ground counts as much closer the more unseen ground lies
    public float wideBonus = 8f;          // within this of it (metres per unseen cell)

    public readonly List<Vector3> Cells = new List<Vector3>();
    bool[] covered = new bool[0];
    // Been within walkRadius of: it knows it has been there even if it saw little in the dark (owner, 2026-12-07:
    // after the ritual the wide search took it back through woods it had walked at night, not to the open ground
    // on the other side). Only the wide search reads it.
    bool[] walked = new bool[0];
    // Looked over from within closeLook: kept when it starts over (ForgetFar).
    bool[] closeSeen = new bool[0];
    public float closeLook = 15f;
    public float walkRadius = 30f;
    readonly Dictionary<long, int> byKey = new Dictionary<long, int>();
    public int CoveredCount { get; private set; }
    public float CoveredFraction => Cells.Count > 0 ? (float)CoveredCount / Cells.Count : 1f;

    public BotExploreMap(IEnumerable<Vector3> cells, float cellSize)
    {
        CellSize = cellSize;
        foreach (var c in cells) Add(c);
        covered = new bool[Cells.Count];
        walked = new bool[Cells.Count];
        closeSeen = new bool[Cells.Count];
    }

    void Add(Vector3 c)
    {
        long key = Key(c);
        if (byKey.ContainsKey(key)) return;
        byKey[key] = Cells.Count;
        Cells.Add(c);
    }

    long Key(Vector3 p) => Key(Mathf.FloorToInt(p.x / CellSize), Mathf.FloorToInt(p.z / CellSize));
    static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;

    public bool IsCovered(int cell) => cell >= 0 && cell < covered.Length && covered[cell];

    public void Cover(int cell)
    {
        if (cell < 0 || cell >= covered.Length || covered[cell]) return;
        covered[cell] = true;
        CoveredCount++;
    }

    public void ForgetAll()
    {
        Array.Clear(covered, 0, covered.Length);
        Array.Clear(walked, 0, walked.Length);
        Array.Clear(closeSeen, 0, closeSeen.Length);
        CoveredCount = 0;
    }

    // Starting over (owner, 2026-12-09: at 84 % it forgot everything and explored the whole map again): forget only
    // the ground it looked over from farther than closeLook; what it saw close by stays looked over. Returns how
    // many cells it forgot.
    public int ForgetFar()
    {
        int n = 0;
        for (int i = 0; i < covered.Length; i++)
            if (covered[i] && !closeSeen[i]) { covered[i] = false; CoveredCount--; n++; }
        return n;
    }

    public bool IsWalked(int cell) => cell >= 0 && cell < walked.Length && walked[cell];

    // It is at `position`: the cells within walkRadius count as been to.
    public void Walk(Vector3 position)
    {
        CellsNear(position, walkRadius, walkScratch);
        foreach (int i in walkScratch) walked[i] = true;
    }

    readonly List<int> walkScratch = new List<int>();

    // The cells within `radius` (flat) of `point`.
    public void CellsNear(Vector3 point, float radius, List<int> result)
    {
        result.Clear();
        int r = Mathf.CeilToInt(radius / CellSize);
        int cx = Mathf.FloorToInt(point.x / CellSize), cz = Mathf.FloorToInt(point.z / CellSize);
        for (int x = cx - r; x <= cx + r; x++)
            for (int z = cz - r; z <= cz + r; z++)
            {
                if (!byKey.TryGetValue(Key(x, z), out int i)) continue;
                Vector3 d = Cells[i] - point;
                d.y = 0f;
                if (d.magnitude <= radius) result.Add(i);
            }
    }

    readonly List<int> scratch = new List<int>();

    // One look: cells close by are covered; farther ones up to `range` (default lookCover, at most lookCoverMax)
    // when `canSee` says they are in clear view.
    // `facing`: if given, the close cells count only when it says they are in front (owner, 2026-12-09: it walked
    // within 2 m of a candle looking sideways, and the ground there counted as looked over).
    public void Look(Vector3 position, Func<Vector3, bool> canSee, float range = -1f, Func<Vector3, bool> facing = null)
    {
        CellsNear(position, range > 0f ? Mathf.Min(range, lookCoverMax) : lookCover, scratch);
        foreach (int i in scratch)
        {
            if (covered[i]) continue;
            Vector3 d = Cells[i] - position;
            d.y = 0f;
            if ((d.magnitude <= nearCover && (facing == null || facing(Cells[i]))) || (canSee != null && canSee(Cells[i] + Vector3.up * 0.3f)))
            {
                Cover(i);
                if (d.magnitude <= closeLook) closeSeen[i] = true;
            }
        }
    }

    // The uncovered cell to explore next: near, ahead of `heading`, not far uphill and in open uncovered ground;
    // around a lamp the bot reached, much preferred. -1 when everything is covered (or skipped).
    // `wide`: a wide search (after the ritual, for the truck it has not seen; owner, 2026-12-07): the middle of
    // the largest stretches of ground it has not seen come first, even far away, rather than gaps near it, and
    // the way it was heading does not matter.
    public int Next(Vector3 position, Vector3 heading, IList<Vector3> lampsReached, Func<int, bool> skipped, bool wide = false)
    {
        heading.y = 0f;
        bool hasHeading = heading.sqrMagnitude > 0.01f;
        int best = -1;
        float bestScore = float.MaxValue;
        for (int i = 0; i < Cells.Count; i++)
        {
            if (covered[i] || (wide && walked[i]) || (skipped != null && skipped(i))) continue;
            Vector3 d = Cells[i] - position;
            d.y = 0f;
            float distance = d.magnitude;
            float score = distance;
            if (wide) score -= wideBonus * UncoveredWithin(i, wideRadius);
            else
            {
                if (hasHeading && distance > 0.01f) score *= 1f + turnWeight * Vector3.Angle(heading, d) / 180f;
                score -= clusterBonus * UncoveredNeighbours(i);
            }
            score += climbWeight * Mathf.Max(0f, Cells[i].y - position.y);
            if (lampsReached != null)
                foreach (var lamp in lampsReached)
                {
                    Vector3 l = Cells[i] - lamp;
                    l.y = 0f;
                    if (l.magnitude <= lampSearchRadius) { score -= lampBonus; break; }
                }
            if (score < bestScore) { bestScore = score; best = i; }
        }
        return best;
    }

    // The cell `point` lies in, or -1 (no walkable ground there).
    public int CellAt(Vector3 point) =>
        byKey.TryGetValue(Key(point), out int i) ? i : -1;

    readonly List<int> nearScratch = new List<int>();

    // How many cells within `radius` of `point` it has not looked over yet (look-ahead exploring, BotObjectives).
    public int UncoveredNear(Vector3 point, float radius)
    {
        CellsNear(point, radius, nearScratch);
        int n = 0;
        foreach (int i in nearScratch) if (!covered[i]) n++;
        return n;
    }

    // The share of the cells within `radius` of `point` it has not looked over yet (0 to 1; 0 with no cells).
    public float UnseenShareNear(Vector3 point, float radius)
    {
        CellsNear(point, radius, nearScratch);
        if (nearScratch.Count == 0) return 0f;
        int n = 0;
        foreach (int i in nearScratch) if (!covered[i]) n++;
        return (float)n / nearScratch.Count;
    }

    readonly List<int> wideScratch = new List<int>();

    int UncoveredWithin(int cell, float radius)
    {
        CellsNear(Cells[cell], radius, wideScratch);
        int n = 0;
        foreach (int i in wideScratch) if (!covered[i] && !walked[i]) n++;
        return n;
    }

    int UncoveredNeighbours(int cell)
    {
        int cx = Mathf.FloorToInt(Cells[cell].x / CellSize), cz = Mathf.FloorToInt(Cells[cell].z / CellSize);
        int n = 0;
        for (int x = cx - 1; x <= cx + 1; x++)
            for (int z = cz - 1; z <= cz + 1; z++)
                if ((x != cx || z != cz) && byKey.TryGetValue(Key(x, z), out int i) && !covered[i]) n++;
        return n;
    }

    // ---------- Built from the scene ----------

    static BotExploreMap cached;
    static int cachedScene = -1;

    // The walkable ground inside the zones, reachable from `from`, one point per cell. Built once per scene (the
    // map does not change during a run); each call returns a fresh copy with nothing covered.
    public static BotExploreMap Build(Vector3 from, float cellSize = 10f)
    {
        int scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;
        if (cached == null || cachedScene != scene || !Mathf.Approximately(cached.CellSize, cellSize))
        {
            cached = new BotExploreMap(FindCells(from, cellSize), cellSize);
            cachedScene = scene;
        }
        return new BotExploreMap(cached.Cells, cellSize);
    }

    static List<Vector3> FindCells(Vector3 from, float cellSize)
    {
        var result = new List<Vector3>();
        var zones = new List<Zone>();
        foreach (var z in ZoneRegistry.All) if (z != null && z.Area > 0f) zones.Add(z);
        if (zones.Count == 0) return result;

        // The zones' footprint.
        float minX = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxZ = float.MinValue;
        foreach (var z in zones)
        {
            Vector2 half = z.Size * 0.5f;
            var rot = Quaternion.Euler(0f, z.transform.eulerAngles.y, 0f);
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    Vector3 c = z.transform.position + rot * new Vector3(sx * half.x, 0f, sz * half.y);
                    minX = Mathf.Min(minX, c.x); maxX = Mathf.Max(maxX, c.x);
                    minZ = Mathf.Min(minZ, c.z); maxZ = Mathf.Max(maxZ, c.z);
                }
        }

        var filter = new NavMeshQueryFilter { agentTypeID = 0, areaMask = NavMesh.AllAreas };
        bool hasStart = NavMesh.SamplePosition(from, out NavMeshHit start, 5f, filter);
        int ground = LayerMask.GetMask("WhatIsGround");
        if (ground == 0) ground = Physics.DefaultRaycastLayers;
        var path = new NavMeshPath();
        for (int x = Mathf.FloorToInt(minX / cellSize); x <= Mathf.FloorToInt(maxX / cellSize); x++)
            for (int z = Mathf.FloorToInt(minZ / cellSize); z <= Mathf.FloorToInt(maxZ / cellSize); z++)
            {
                var top = new Vector3((x + 0.5f) * cellSize, 1000f, (z + 0.5f) * cellSize);
                if (!Physics.Raycast(top, Vector3.down, out RaycastHit hit, 2000f, ground, QueryTriggerInteraction.Ignore)) continue;
                if (!NavMesh.SamplePosition(hit.point, out NavMeshHit onMesh, cellSize * 0.5f, filter)) continue;
                Vector3 p = onMesh.position;
                if (Mathf.FloorToInt(p.x / cellSize) != x || Mathf.FloorToInt(p.z / cellSize) != z) continue;
                if (ZoneRegistry.ZoneAt(p, zones) == null) continue;
                if (hasStart && !(NavMesh.CalculatePath(start.position, p, filter, path) && path.status == NavMeshPathStatus.PathComplete)) continue;
                result.Add(p);
            }
        return result;
    }
}
