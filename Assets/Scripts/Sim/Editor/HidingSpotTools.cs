using System.Text;
using UnityEditor;
using UnityEngine;

// Editor tools for hiding spots (stage 4e):
//   Lostlight > Map > Make Hiding Spots From Selection   adds a HidingSpot to each selected object
//   Lostlight > Map > Check Hiding Spots                 lists the spots, their sizes and spacing
// Search points are checked by Lostlight > Map > Check Navigation.
public static class HidingSpotTools
{
    [MenuItem("Lostlight/Map/Make Hiding Spots From Selection")]
    public static void MakeFromSelection()
    {
        int added = 0;
        foreach (var go in Selection.gameObjects)
        {
            if (go.GetComponent<HidingSpot>() != null) continue;
            var spot = Undo.AddComponent<HidingSpot>(go);
            spot.spotId = MakeId(go.name);
            added++;
        }
        Debug.Log($"[HidingSpots] Added {added} hiding spot(s). Give each a unique spotId, then run Lostlight > Map > Check Hiding Spots.");
    }

    [MenuItem("Lostlight/Map/Make Hiding Spots From Selection", true)]
    static bool CanMake() => Selection.gameObjects.Length > 0;

    [MenuItem("Lostlight/Map/Check Hiding Spots")]
    public static void CheckSpots()
    {
        var spots = Object.FindObjectsByType<HidingSpot>(FindObjectsSortMode.None);
        var report = new StringBuilder($"[HidingSpots] {spots.Length} hiding spot(s) in the open scene\n");
        int problems = 0;
        var ids = new System.Collections.Generic.HashSet<string>();

        foreach (var s in spots)
        {
            Bounds b = s.Footprint;
            report.AppendLine($"  '{s.Id}' ({s.name}): footprint {b.size.x:0.0} x {b.size.z:0.0} m, height {b.size.y:0.0} m");
            if (!ids.Add(s.Id)) { problems++; report.AppendLine($"  PROBLEM: id '{s.Id}' is used more than once."); }
            if (b.size.x < 1.2f || b.size.z < 1.2f)
                report.AppendLine($"  NOTE: '{s.Id}' is smaller than 1.2 m across; the player may not fit (raise footprintScale or the bush's scale).");

            float nearest = float.MaxValue;
            string nearestId = null;
            foreach (var o in spots)
            {
                if (o == s) continue;
                float d = Vector2.Distance(new Vector2(b.center.x, b.center.z), new Vector2(o.Footprint.center.x, o.Footprint.center.z));
                if (d < nearest) { nearest = d; nearestId = o.Id; }
            }
            if (nearestId != null && nearest < 25f)
                report.AppendLine($"  NOTE: '{s.Id}' is {nearest:0} m from '{nearestId}' (map rule C suggests at least 25 m).");
        }
        if (spots.Length == 0) report.AppendLine("  No spots: select the bushes and use Lostlight > Map > Make Hiding Spots From Selection.");
        report.AppendLine("Run Lostlight > Map > Check Navigation to check the Stalker can reach each spot.");
        report.AppendLine(problems == 0 ? "RESULT: OK" : $"RESULT: {problems} problem(s)");
        if (problems == 0) Debug.Log(report.ToString()); else Debug.LogWarning(report.ToString());
    }

    static string MakeId(string name)
    {
        var sb = new StringBuilder();
        foreach (char c in name.ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(c)) sb.Append(c);
            else if (sb.Length > 0 && sb[sb.Length - 1] != '_') sb.Append('_');
        }
        return sb.ToString().Trim('_');
    }
}
