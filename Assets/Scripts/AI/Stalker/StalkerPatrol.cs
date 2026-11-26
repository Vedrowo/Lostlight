using System.Collections.Generic;
using UnityEngine;

// Patrol areas (roadmap stage 4g, D27). The Stalker patrols by area, never by where the player is:
// with zones in the scene each zone is an area, holding the patrol points inside it (a point outside every
// zone joins the nearest zone); without zones (the old map) every patrol point is its own area.
// A zone without points is patrolled through random reachable spots inside it.
public class PatrolArea
{
    public string Id;
    public Zone Zone;                       // null when the area is a single patrol point
    public readonly List<Transform> Points = new List<Transform>();

    public Vector3 Centre
    {
        get
        {
            if (Zone != null) return Zone.transform.position;
            if (Points.Count > 0 && Points[0] != null) return Points[0].position;
            return Vector3.zero;
        }
    }
}

public static class StalkerPatrol
{
    // Groups the patrol points into areas.
    public static List<PatrolArea> BuildAreas(Transform[] patrolPoints, IReadOnlyList<Zone> zones)
    {
        var areas = new List<PatrolArea>();
        if (zones != null && zones.Count > 0)
        {
            var byZone = new Dictionary<Zone, PatrolArea>();
            var sorted = new List<Zone>(zones);
            sorted.RemoveAll(z => z == null);
            sorted.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            foreach (var z in sorted)
            {
                var a = new PatrolArea { Id = z.Id, Zone = z };
                byZone[z] = a;
                areas.Add(a);
            }
            if (patrolPoints != null)
                foreach (var p in patrolPoints)
                {
                    if (p == null) continue;
                    Zone z = ZoneRegistry.ZoneAt(p.position, sorted) ?? ZoneRegistry.Nearest(p.position, sorted);
                    if (z != null) byZone[z].Points.Add(p);
                }
        }
        else if (patrolPoints != null)
        {
            foreach (var p in patrolPoints)
                if (p != null) areas.Add(new PatrolArea { Id = p.name, Points = { p } });
        }
        return areas;
    }

    // The area a position belongs to: its zone, or (without zones) the nearest single-point area within 20 m.
    public static PatrolArea AreaAt(IReadOnlyList<PatrolArea> areas, Vector3 position)
    {
        PatrolArea nearest = null;
        float best = 20f;
        foreach (var a in areas)
        {
            if (a.Zone != null)
            {
                if (a.Zone.Contains(position)) return a;
                continue;
            }
            float d = Vector3.Distance(a.Centre, position);
            if (d < best) { best = d; nearest = a; }
        }
        return nearest;
    }

    // The next area to patrol: among the `choiceCount` least recently checked (never checked first;
    // equally old ones nearest first), one chosen at random, nearer ones more likely. The current area
    // is skipped when there is another. `random01` returns a value in [0, 1).
    public static PatrolArea ChooseNext(IReadOnlyList<PatrolArea> areas, System.Func<string, float> lastChecked,
                                        Vector3 position, PatrolArea current, int choiceCount, System.Func<float> random01)
    {
        var candidates = new List<PatrolArea>();
        foreach (var a in areas)
            if (a != current) candidates.Add(a);
        if (candidates.Count == 0)
        {
            if (current != null) candidates.Add(current);
            else return null;
        }

        candidates.Sort((a, b) =>
        {
            int c = lastChecked(a.Id).CompareTo(lastChecked(b.Id));
            if (c != 0) return c;
            return Vector3.Distance(position, a.Centre).CompareTo(Vector3.Distance(position, b.Centre));
        });

        int n = Mathf.Clamp(choiceCount, 1, candidates.Count);
        float total = 0f;
        var weights = new float[n];
        for (int i = 0; i < n; i++)
        {
            weights[i] = 1f / (Vector3.Distance(position, candidates[i].Centre) + 20f);
            total += weights[i];
        }
        float r = random01() * total;
        for (int i = 0; i < n; i++)
        {
            r -= weights[i];
            if (r < 0f) return candidates[i];
        }
        return candidates[n - 1];
    }
}
