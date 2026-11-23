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
            { problems++; report.AppendLine($"  PROBLEM: zone '{kv.Key.Id}' has no patrol point."); }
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
