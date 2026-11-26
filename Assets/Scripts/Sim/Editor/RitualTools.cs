using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Editor tools for the ritual (stage 4f, D32). See Documentation/STAGE4_PLAN.md, "Unity setup for step 4f".
//   Lostlight > Ritual > Set Up Ritual Site (Selected Circle)     RitualSite, 3 slots, Stalker point, flame material
//   Lostlight > Ritual > Make Ritual Candles From Selection       RitualCandle on each selected candle
//   Lostlight > Ritual > Check Ritual                             lists candles, slots and spacing
// Candle and Stalker point positions are also checked by Lostlight > Map > Check Navigation.
public static class RitualTools
{
    const string FlameMaterialPath = "Assets/Models/Candle/CandleFlame.mat";

    [MenuItem("Lostlight/Ritual/Set Up Ritual Site (Selected Circle)")]
    public static void SetUpSite()
    {
        var go = Selection.activeGameObject;
        if (go == null) { Debug.LogWarning("[Ritual] Select the ritual circle first."); return; }

        var site = go.GetComponent<RitualSite>();
        if (site == null) site = Undo.AddComponent<RitualSite>(go);
        Undo.RecordObject(site, "Set Up Ritual Site");
        site.maxInteractDistance = 4.5f;
        site.lookAngle = 60f;

        // Size of the circle, to lay the default slots out on it.
        Bounds b = new Bounds(go.transform.position, Vector3.one * 4f);
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length > 0) { b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); }
        float radius = Mathf.Max(0.5f, Mathf.Min(b.extents.x, b.extents.z) * 0.6f);
        float top = b.max.y;

        int n = Mathf.Max(3, site.candleSlots != null ? site.candleSlots.Length : 3);
        if (site.candleSlots == null || site.candleSlots.Length != n) site.candleSlots = new Transform[n];
        int created = 0;
        for (int i = 0; i < n; i++)
        {
            if (site.candleSlots[i] != null) continue;
            float a = Mathf.PI * 2f * i / n + Mathf.PI * 0.5f;
            var slot = new GameObject($"CandleSlot{i + 1}");
            Undo.RegisterCreatedObjectUndo(slot, "Set Up Ritual Site");
            slot.transform.SetParent(go.transform, true);
            slot.transform.position = GroundAt(new Vector3(b.center.x + Mathf.Cos(a) * radius, top + 2f, b.center.z + Mathf.Sin(a) * radius), top);
            slot.transform.rotation = Quaternion.identity;
            site.candleSlots[i] = slot.transform;
            created++;
        }
        if (site.stalkerPoint == null)
        {
            var p = new GameObject("StalkerPoint");
            Undo.RegisterCreatedObjectUndo(p, "Set Up Ritual Site");
            p.transform.SetParent(go.transform, true);
            p.transform.position = GroundAt(new Vector3(b.center.x, top + 2f, b.center.z), top);
            site.stalkerPoint = p.transform;
            created++;
        }
        if (site.flameMaterial == null) site.flameMaterial = GetOrCreateFlameMaterial();

        PrefabUtility.RecordPrefabInstancePropertyModifications(site);
        EditorSceneManager.MarkSceneDirty(go.scene);
        Debug.Log($"[Ritual] Ritual site set up on '{go.name}' ({created} marker(s) created). Move CandleSlot1-{n} onto the circle's candle spots " +
                  "(orange gizmos) and StalkerPoint to where the Stalker should stand (blue), then run Lostlight > Ritual > Check Ritual.");
    }

    [MenuItem("Lostlight/Ritual/Set Up Ritual Site (Selected Circle)", true)]
    static bool CanSetUpSite() => Selection.activeGameObject != null;

    [MenuItem("Lostlight/Ritual/Make Ritual Candles From Selection")]
    public static void MakeCandles()
    {
        var existing = new HashSet<string>();
        foreach (var c in Object.FindObjectsByType<RitualCandle>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            existing.Add(c.Id);

        int added = 0;
        foreach (var go in Selection.gameObjects)
        {
            if (go.GetComponent<RitualCandle>() != null) continue;
            var candle = Undo.AddComponent<RitualCandle>(go);
            int k = existing.Count + 1;
            while (existing.Contains("candle_" + k)) k++;
            candle.candleId = "candle_" + k;
            candle.lookAngle = 35f;
            existing.Add(candle.candleId);
            PrefabUtility.RecordPrefabInstancePropertyModifications(candle);
            added++;
        }
        if (added > 0) EditorSceneManager.MarkSceneDirty(Selection.gameObjects[0].scene);
        Debug.Log($"[Ritual] Made {added} ritual candle(s). Run Lostlight > Ritual > Check Ritual.");
    }

    [MenuItem("Lostlight/Ritual/Make Ritual Candles From Selection", true)]
    static bool CanMakeCandles() => Selection.gameObjects.Length > 0;

    [MenuItem("Lostlight/Ritual/Check Ritual")]
    public static void CheckRitual()
    {
        var report = new StringBuilder("[Ritual] Ritual check for the open scene\n");
        int problems = 0;

        var sites = Object.FindObjectsByType<RitualSite>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        if (sites.Length != 1) { problems++; report.AppendLine($"  PROBLEM: {sites.Length} ritual sites (need exactly 1)."); }
        RitualSite site = sites.Length > 0 ? sites[0] : null;
        int slots = 0;
        if (site != null)
        {
            if (site.candleSlots == null || site.candleSlots.Length == 0) { problems++; report.AppendLine("  PROBLEM: the site has no candle slots."); }
            else
            {
                for (int i = 0; i < site.candleSlots.Length; i++)
                {
                    if (site.candleSlots[i] == null) { problems++; report.AppendLine($"  PROBLEM: candle slot {i + 1} is empty."); }
                    else slots++;
                }
            }
            report.AppendLine($"Site '{site.name}': {slots} slot(s), {site.activeCandleCount} candle(s) per run, seed {(site.fixedSeed >= 0 ? site.fixedSeed.ToString() : "random")}.");
            if (site.stalkerPoint == null) report.AppendLine("  NOTE: no Stalker point; the Stalker is moved to the circle's centre.");
            if (site.flameMaterial == null) report.AppendLine("  NOTE: no flame material; flames fall back to Shader.Find, which may fail in builds. Run Set Up Ritual Site again.");
            if (site.activeCandleCount < slots) { problems++; report.AppendLine($"  PROBLEM: {site.activeCandleCount} candle(s) per run cannot fill {slots} slots."); }
        }

        var candles = Object.FindObjectsByType<RitualCandle>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        var ids = new HashSet<string>();
        foreach (var c in candles)
        {
            report.AppendLine($"  candle '{c.Id}' ({c.name}) at {c.transform.position}");
            if (!ids.Add(c.Id)) { problems++; report.AppendLine($"  PROBLEM: candle id '{c.Id}' is used more than once."); }
            float nearest = float.MaxValue; string nearestId = null;
            foreach (var o in candles)
            {
                if (o == c) continue;
                float d = Vector3.Distance(c.transform.position, o.transform.position);
                if (d < nearest) { nearest = d; nearestId = o.Id; }
            }
            if (nearestId != null && nearest < 25f) report.AppendLine($"  NOTE: '{c.Id}' is {nearest:0} m from '{nearestId}' (spread them out; 25 m or more suggested).");
            if (site != null && Vector3.Distance(c.transform.position, site.transform.position) < 30f)
                report.AppendLine($"  NOTE: '{c.Id}' is close to the ritual site.");
        }
        int perRun = site != null ? site.activeCandleCount : 3;
        if (candles.Length < perRun) { problems++; report.AppendLine($"  PROBLEM: {candles.Length} candle(s) in the scene, {perRun} needed per run."); }
        else if (candles.Length < 5) report.AppendLine($"  NOTE: {candles.Length} candle spots; D32 plans 5, so a run's 3 are a real choice.");

        report.AppendLine("Run Lostlight > Map > Check Navigation to check the Stalker can reach the candles and the circle.");
        report.AppendLine(problems == 0 ? "RESULT: OK" : $"RESULT: {problems} problem(s)");
        if (problems == 0) Debug.Log(report.ToString()); else Debug.LogWarning(report.ToString());
    }

    // The highest solid surface below `from`, or `fallbackY` if none.
    static Vector3 GroundAt(Vector3 from, float fallbackY)
    {
        if (Physics.Raycast(from, Vector3.down, out RaycastHit hit, 20f, ~0, QueryTriggerInteraction.Ignore))
            return hit.point;
        return new Vector3(from.x, fallbackY, from.z);
    }

    static Material GetOrCreateFlameMaterial()
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(FlameMaterialPath);
        if (m != null) return m;
        var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null) { Debug.LogWarning("[Ritual] URP Particles/Unlit shader not found; no flame material created."); return null; }
        m = new Material(shader) { name = "CandleFlame" };
        CandleFlame.SetUpAdditive(m);
        AssetDatabase.CreateAsset(m, FlameMaterialPath);
        AssetDatabase.SaveAssets();
        Debug.Log($"[Ritual] Created {FlameMaterialPath}.");
        return m;
    }
}
