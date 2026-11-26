using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

// Editor tools for zones (roadmap stage 4d). See Documentation/STAGE4_PLAN.md, "Unity setup for step 4d".
public static class ZoneTools
{
    // ---------- Create ----------

    // Adds a zone under a "Zones" parent at the centre of the Scene view, sized 60 x 60 m, and selects it.
    [MenuItem("Lostlight/Map/Create Zone")]
    public static void CreateZone()
    {
        var parent = GameObject.Find("Zones");
        if (parent == null)
        {
            parent = new GameObject("Zones");
            Undo.RegisterCreatedObjectUndo(parent, "Create Zones parent");
        }

        Vector3 pos = SceneView.lastActiveSceneView != null ? SceneView.lastActiveSceneView.pivot : Vector3.zero;
        if (Physics.Raycast(pos + Vector3.up * 500f, Vector3.down, out RaycastHit hit, 1000f))
            pos = hit.point;

        int n = 1;
        var existing = new HashSet<string>(Object.FindObjectsByType<Zone>(FindObjectsInactive.Include, FindObjectsSortMode.None).Select(z => z.Id));
        while (existing.Contains("zone_" + n)) n++;

        var go = new GameObject("Zone_" + n);
        Undo.RegisterCreatedObjectUndo(go, "Create Zone");
        go.transform.SetParent(parent.transform, true);
        go.transform.position = pos;
        go.transform.localScale = new Vector3(60f, 60f, 60f);
        var zone = go.AddComponent<Zone>();
        zone.zoneId = "zone_" + n;
        zone.displayName = "Zone " + n;
        zone.gizmoColor = Color.HSVToRGB((n * 0.137f) % 1f, 0.75f, 1f);

        Selection.activeGameObject = go;
        EditorSceneManager.MarkSceneDirty(go.scene);
    }

    // ---------- Suggested layout for MainGame 1 ----------

    // A first zone layout for MainGame 1 (2026-11-23), worked out from where the landmarks, patrol points,
    // tunnels and hiding spots are. Four rows from south to north, edges touching, no overlaps. It is a
    // starting point: move, resize and rename the zones to fit the map, then run Check Zones.
    // (id, display name, tags, centre x, centre z, size x, size z)
    static readonly (string id, string name, ZoneTags tags, float x, float z, float sx, float sz)[] SuggestedMainGame1 =
    {
        // South row, z -440 to -300
        ("camp",            "Camp",               ZoneTags.Camp,                    85f, -370f, 130f, 140f),
        ("south_woods",     "South Woods",        ZoneTags.Forest,                 185f, -370f,  70f, 140f),
        ("camp_tunnel",     "Camp Tunnel",        ZoneTags.Path,                   255f, -370f,  70f, 140f),
        ("ritual_site",     "Ritual Site",        ZoneTags.Ritual | ZoneTags.Open, 360f, -370f, 140f, 140f),
        // Middle row, z -300 to -150
        ("west_tunnel",     "West Tunnel",        ZoneTags.Path,                    90f, -225f, 140f, 150f),
        ("central_woods",   "Central Woods",      ZoneTags.Forest,                 220f, -225f, 120f, 150f),
        ("east_woods",      "East Woods",         ZoneTags.Forest,                 355f, -225f, 150f, 150f),
        // North-middle row, z -150 to -40 (the north-west zone runs on to z 60)
        ("north_west",      "North West",         ZoneTags.Forest,                  90f,  -45f, 140f, 210f),
        ("north_central",   "North Central",      ZoneTags.Forest,                 220f,  -95f, 120f, 110f),
        ("north_east",      "North East",         ZoneTags.Forest,                 355f,  -95f, 150f, 110f),
        // North row, z -40 to 90
        ("stalker_den",     "Stalker's Den",      ZoneTags.Lair,                   220f,   25f, 120f, 130f),
        ("truck",           "Truck",              ZoneTags.Open | ZoneTags.Edge,   355f,   10f, 150f, 100f),
    };

    [MenuItem("Lostlight/Map/Create Suggested Zones (MainGame 1)")]
    public static void CreateSuggestedZones()
    {
        if (Object.FindObjectsByType<Zone>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length > 0)
        {
            Debug.LogWarning("[Zones] The scene already has zones; the suggested layout is only created in a scene without any. Delete them first if you want it.");
            return;
        }

        var parent = GameObject.Find("Zones");
        if (parent == null)
        {
            parent = new GameObject("Zones");
            Undo.RegisterCreatedObjectUndo(parent, "Create Zones parent");
        }

        int n = 0;
        foreach (var s in SuggestedMainGame1)
        {
            // Put the box on the ground so its gizmo is easy to see; the height does not matter for zones.
            Vector3 pos = new Vector3(s.x, 30f, s.z);
            if (Physics.Raycast(new Vector3(s.x, 600f, s.z), Vector3.down, out RaycastHit hit, 1200f, ~0, QueryTriggerInteraction.Ignore))
                pos.y = hit.point.y;

            var go = new GameObject("Zone_" + s.id);
            Undo.RegisterCreatedObjectUndo(go, "Create Suggested Zones");
            go.transform.SetParent(parent.transform, true);
            go.transform.position = pos;
            go.transform.localScale = new Vector3(s.sx, 80f, s.sz);
            var zone = go.AddComponent<Zone>();
            zone.zoneId = s.id;
            zone.displayName = s.name;
            zone.tags = s.tags;
            zone.gizmoColor = Color.HSVToRGB((++n * 0.137f) % 1f, 0.75f, 1f);
        }

        Selection.activeGameObject = parent;
        EditorSceneManager.MarkSceneDirty(parent.scene);
        Debug.Log($"[Zones] Created {n} suggested zones under 'Zones'. Adjust them to the map, then run Lostlight > Map > Check Zones.");
    }

    // ---------- Suggested patrol points for MainGame 1 ----------

    // Extra patrol points so each suggested zone has 2 to 3 (2026-11-23). Chosen from the landmarks,
    // tunnel entrances and hiding bushes; positions are approximate (x, z) and are snapped to the
    // Stalker's NavMesh. (zone it is meant for, x, z)
    static readonly (string zone, float x, float z)[] SuggestedPatrolMainGame1 =
    {
        ("camp",           50f, -405f),
        ("south_woods",   190f, -410f),
        ("camp_tunnel",   230f, -320f),
        ("ritual_site",   380f, -400f),
        ("ritual_site",   335f, -345f),
        ("west_tunnel",    70f, -270f),
        ("west_tunnel",    65f, -170f),
        ("central_woods", 205f, -178f),
        ("central_woods", 245f, -210f),
        ("central_woods", 185f, -260f),
        ("east_woods",    380f, -270f),
        ("east_woods",    395f, -185f),
        ("north_west",     60f,   10f),
        ("north_central", 245f, -120f),
        ("stalker_den",   205f,    0f),
        ("stalker_den",   250f,   10f),
        ("truck",         350f,    5f),
        ("truck",         410f,   30f),
    };

    const float SuggestedPointSnapRange = 10f;   // how far a point may move to reach the Stalker NavMesh
    const float SuggestedPointMinSpacing = 15f;  // skip a point this close to an existing one

    // Adds the suggested patrol points under the "Points" object and appends them to the Stalker's
    // patrolPoints list. Points already covered by an existing one, off the Stalker NavMesh or not reachable
    // from the Stalker are skipped and reported, so running it twice adds nothing new. Undo reverts it.
    [MenuItem("Lostlight/Map/Create Suggested Patrol Points (MainGame 1)")]
    public static void CreateSuggestedPatrolPoints()
    {
        var stalker = Object.FindAnyObjectByType<StalkerMove>();
        if (stalker == null) { Debug.LogWarning("[Patrol] No StalkerMove in the open scene."); return; }
        var agent = stalker.GetComponent<NavMeshAgent>();
        var filter = new NavMeshQueryFilter { agentTypeID = agent != null ? agent.agentTypeID : 0, areaMask = NavMesh.AllAreas };
        bool haveStart = NavMesh.SamplePosition(stalker.transform.position, out NavMeshHit startHit, 3f, filter);

        var parent = GameObject.Find("Points");
        if (parent == null)
        {
            parent = new GameObject("Points");
            Undo.RegisterCreatedObjectUndo(parent, "Create Points parent");
        }

        var list = new List<Transform>();
        if (stalker.patrolPoints != null) foreach (var p in stalker.patrolPoints) if (p != null) list.Add(p);

        // Continue the existing "PointN" numbering.
        int next = 1;
        foreach (Transform child in parent.transform)
        {
            var m = System.Text.RegularExpressions.Regex.Match(child.name, @"^Point(\d+)");
            if (m.Success) next = Mathf.Max(next, int.Parse(m.Groups[1].Value) + 1);
        }

        var zones = Object.FindObjectsByType<Zone>(FindObjectsSortMode.None);
        var report = new StringBuilder("[Patrol] Suggested patrol points\n");
        var path = new NavMeshPath();
        int added = 0;
        foreach (var s in SuggestedPatrolMainGame1)
        {
            string label = $"{s.zone} ({s.x:0}, {s.z:0})";
            if (!TryGroundAt(s.x, s.z, out Vector3 ground)) { report.AppendLine($"  SKIPPED {label}: no ground found."); continue; }
            if (!NavMesh.SamplePosition(ground, out NavMeshHit hit, SuggestedPointSnapRange, filter))
            { report.AppendLine($"  SKIPPED {label}: no Stalker NavMesh within {SuggestedPointSnapRange:0} m."); continue; }
            if (haveStart && (!NavMesh.CalculatePath(startHit.position, hit.position, filter, path) || path.status != NavMeshPathStatus.PathComplete))
            { report.AppendLine($"  SKIPPED {label}: not reachable from the Stalker."); continue; }

            Transform near = null;
            foreach (var p in list)
                if (Vector2.Distance(new Vector2(p.position.x, p.position.z), new Vector2(hit.position.x, hit.position.z)) < SuggestedPointMinSpacing) { near = p; break; }
            if (near != null) { report.AppendLine($"  SKIPPED {label}: '{near.name}' is already within {SuggestedPointMinSpacing:0} m."); continue; }

            var go = new GameObject("Point" + next++);
            Undo.RegisterCreatedObjectUndo(go, "Create Suggested Patrol Points");
            go.transform.SetParent(parent.transform, true);
            go.transform.position = hit.position;
            list.Add(go.transform);
            added++;

            var zone = ZoneRegistry.ZoneAt(hit.position, zones);
            string inZone = zone != null ? zone.Id : "no zone";
            string moved = Vector2.Distance(new Vector2(s.x, s.z), new Vector2(hit.position.x, hit.position.z)) > 1f ? $", moved to ({hit.position.x:0}, {hit.position.z:0})" : "";
            report.AppendLine($"  ADDED '{go.name}' for {label}{moved}, in {inZone}.");
        }

        if (added > 0)
        {
            Undo.RecordObject(stalker, "Create Suggested Patrol Points");
            stalker.patrolPoints = list.ToArray();
            PrefabUtility.RecordPrefabInstancePropertyModifications(stalker);
            EditorSceneManager.MarkSceneDirty(stalker.gameObject.scene);
        }
        report.AppendLine($"Added {added} point(s); the Stalker now has {list.Count}. Check them in the Scene view, then run Check Zones and Check Navigation.");
        Debug.Log(report.ToString());
        Selection.activeGameObject = parent;
    }

    // The walkable surface at (x, z): the highest terrain hit (so trees and bushes are ignored and the
    // tunnel floor terrain under the map is not used), else the highest solid hit.
    static bool TryGroundAt(float x, float z, out Vector3 ground)
    {
        ground = default;
        var hits = Physics.RaycastAll(new Vector3(x, 600f, z), Vector3.down, 1200f, ~0, QueryTriggerInteraction.Ignore);
        bool found = false, foundTerrain = false;
        foreach (var h in hits)
        {
            bool isTerrain = h.collider is TerrainCollider;
            if (foundTerrain && !isTerrain) continue;
            if (!found || (isTerrain && !foundTerrain) || h.point.y > ground.y)
            {
                ground = h.point;
                found = true;
                foundTerrain |= isTerrain;
            }
        }
        return found;
    }

    // ---------- Check ----------

    [MenuItem("Lostlight/Map/Check Zones")]
    public static void CheckZones()
    {
        var report = new StringBuilder("[ZoneCheck] Zone report for the open scene\n");
        int problems = 0;

        var zones = Object.FindObjectsByType<Zone>(FindObjectsSortMode.None).OrderBy(z => z.Id).ToList();
        report.AppendLine($"Zones: {zones.Count} (plan: 10 to 14 covering the walkable core, D26)");
        if (zones.Count == 0)
        {
            report.AppendLine("  PROBLEM: no zones. Use Lostlight > Map > Create Zone.");
            Debug.LogWarning(report.ToString());
            return;
        }

        foreach (var z in zones)
            report.AppendLine($"  {z.Id,-16} '{z.displayName}'  {z.Size.x:F0} x {z.Size.y:F0} m  at ({z.transform.position.x:F0}, {z.transform.position.z:F0})  tags {z.tags}");

        // Ids.
        foreach (var z in zones.Where(z => string.IsNullOrWhiteSpace(z.zoneId)))
        { problems++; report.AppendLine($"  PROBLEM: zone '{z.name}' has no zoneId."); }
        foreach (var g in zones.GroupBy(z => z.Id).Where(g => g.Count() > 1))
        { problems++; report.AppendLine($"  PROBLEM: zoneId '{g.Key}' is used {g.Count()} times."); }
        foreach (var z in zones.Where(z => z.Size.x < 1f || z.Size.y < 1f))
        { problems++; report.AppendLine($"  PROBLEM: zone '{z.Id}' has (almost) no area; set scale X and Z."); }

        // Overlaps: sample the smaller zone of each pair on a grid.
        for (int i = 0; i < zones.Count; i++)
            for (int j = i + 1; j < zones.Count; j++)
            {
                float share = OverlapShare(zones[i], zones[j]);
                if (share > 0.01f)
                { problems++; report.AppendLine($"  PROBLEM: '{zones[i].Id}' and '{zones[j].Id}' overlap (about {share * 100f:F0} % of the smaller one)."); }
            }

        // Coverage of walkable ground, measured on the NavMesh inside the rectangle spanned by all zones.
        var tri = NavMesh.CalculateTriangulation();
        if (tri.vertices.Length == 0)
        {
            report.AppendLine("  NOTE: no NavMesh loaded; coverage not checked.");
        }
        else
        {
            Rect span = SpanOf(zones);
            float total = 0f, covered = 0f;
            var uncovered = new Dictionary<Vector2Int, float>();
            for (int t = 0; t + 2 < tri.indices.Length; t += 3)
            {
                Vector3 a = tri.vertices[tri.indices[t]], b = tri.vertices[tri.indices[t + 1]], c = tri.vertices[tri.indices[t + 2]];
                Vector3 centre = (a + b + c) / 3f;
                if (!span.Contains(new Vector2(centre.x, centre.z))) continue;
                float area = Vector3.Cross(b - a, c - a).magnitude * 0.5f;
                total += area;
                if (ZoneRegistry.ZoneAt(centre, zones) != null) covered += area;
                else
                {
                    var cell = new Vector2Int(Mathf.FloorToInt(centre.x / 20f), Mathf.FloorToInt(centre.z / 20f));
                    uncovered.TryGetValue(cell, out float sum);
                    uncovered[cell] = sum + area;
                }
            }
            float pct = total > 0f ? covered / total * 100f : 0f;
            report.AppendLine($"Walkable ground inside the zoned rectangle x {span.xMin:F0}..{span.xMax:F0}, z {span.yMin:F0}..{span.yMax:F0}: {pct:F1} % covered by zones.");
            if (pct < 95f)
            {
                problems++;
                report.AppendLine("  PROBLEM: less than 95 % covered. Largest uncovered spots (20 m cells, centre x, z: m²):");
                foreach (var kv in uncovered.OrderByDescending(kv => kv.Value).Take(8))
                    report.AppendLine($"    ({kv.Key.x * 20 + 10}, {kv.Key.y * 20 + 10}): {kv.Value:F0} m²");
            }
        }

        // Patrol points per zone (plan: at least one per zone).
        var stalker = Object.FindAnyObjectByType<StalkerMove>();
        if (stalker != null && stalker.patrolPoints != null)
        {
            var perZone = zones.ToDictionary(z => z, z => 0);
            foreach (var p in stalker.patrolPoints)
            {
                if (p == null) continue;
                var z = ZoneRegistry.ZoneAt(p.position, zones);
                if (z == null) report.AppendLine($"  NOTE: patrol point '{p.name}' is outside all zones.");
                else perZone[z]++;
            }
            foreach (var kv in perZone.Where(kv => kv.Value == 0))
            report.AppendLine($"  NOTE: zone '{kv.Key.Id}' has no patrol point; the Stalker patrols it through random reachable spots (stage 4g).");
        }

        report.AppendLine(problems == 0 ? "RESULT: OK" : $"RESULT: {problems} problem(s)");
        if (problems == 0) Debug.Log(report.ToString()); else Debug.LogWarning(report.ToString());
    }

    // Share of the smaller zone's footprint that lies inside the other zone (grid sample).
    public static float OverlapShare(Zone a, Zone b)
    {
        Zone small = a.Area <= b.Area ? a : b;
        Zone other = small == a ? b : a;
        const int n = 12;
        int inside = 0;
        Quaternion rot = Quaternion.Euler(0f, small.transform.eulerAngles.y, 0f);
        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
            {
                var local = new Vector3(((i + 0.5f) / n - 0.5f) * small.Size.x, 0f, ((j + 0.5f) / n - 0.5f) * small.Size.y);
                if (other.Contains(small.transform.position + rot * local)) inside++;
            }
        return inside / (float)(n * n);
    }

    static Rect SpanOf(List<Zone> zones)
    {
        float xMin = float.MaxValue, xMax = float.MinValue, zMin = float.MaxValue, zMax = float.MinValue;
        foreach (var z in zones)
        {
            Quaternion rot = Quaternion.Euler(0f, z.transform.eulerAngles.y, 0f);
            Vector2 half = z.Size * 0.5f;
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    Vector3 corner = z.transform.position + rot * new Vector3(sx * half.x, 0f, sz * half.y);
                    xMin = Mathf.Min(xMin, corner.x); xMax = Mathf.Max(xMax, corner.x);
                    zMin = Mathf.Min(zMin, corner.z); zMax = Mathf.Max(zMax, corner.z);
                }
        }
        return Rect.MinMaxRect(xMin, zMin, xMax, zMax);
    }
}
