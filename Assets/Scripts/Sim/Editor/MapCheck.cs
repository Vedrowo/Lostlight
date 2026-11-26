using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

// Map checks for the open scene (roadmap stage 4). Run after every NavMesh bake:
//   Lostlight > Map > Check Navigation
// Reports where NavMesh data is stored, whether the Stalker has its own agent type with a NavMesh,
// and whether every point the Stalker must reach is on its NavMesh and reachable from where it stands.
// Read-only: it changes nothing in the scene.
public static class MapCheck
{
    public const string StalkerAgentName = "Stalker";

    [MenuItem("Lostlight/Map/Check Navigation")]
    public static void CheckNavigation()
    {
        var report = new StringBuilder("[MapCheck] Navigation report for the open scene\n");
        int problems = 0;

        // Agent types defined in Project Settings > Navigation > Agents.
        // Agent type IDs are arbitrary integers: Humanoid is 0, every added type gets a random ID that is
        // often negative. So "found" must be tracked separately; no ID value can mean "not found".
        var agentNames = new List<string>();
        bool stalkerTypeFound = false;
        int stalkerTypeId = 0;
        report.AppendLine($"  [diagnostic] expected name '{StalkerAgentName}' (length {StalkerAgentName.Length})");
        for (int i = 0; i < NavMesh.GetSettingsCount(); i++)
        {
            var settings = NavMesh.GetSettingsByIndex(i);
            string name = NavMesh.GetSettingsNameFromID(settings.agentTypeID);
            agentNames.Add($"{name} (r {settings.agentRadius}, h {settings.agentHeight})");
            report.AppendLine($"  [diagnostic] agent '{name}' (length {name?.Length ?? 0}), ID {settings.agentTypeID}");
            if (name == StalkerAgentName)
            {
                stalkerTypeFound = true;
                stalkerTypeId = settings.agentTypeID;
            }
            else if (name != null && string.Equals(name.Trim(), StalkerAgentName, System.StringComparison.OrdinalIgnoreCase))
            {
                report.AppendLine($"  NOTE: agent '{name}' differs from '{StalkerAgentName}' only in case or spaces; rename it to match exactly.");
            }
        }
        report.AppendLine("Agent types: " + string.Join(", ", agentNames));
        if (!stalkerTypeFound) { problems++; report.AppendLine($"  PROBLEM: no agent type named '{StalkerAgentName}' (D26)."); }

        // NavMesh surfaces: the old bundled NavMeshComponents type (used by MainGame) and the package type.
        var bakedAgentTypes = new HashSet<int>();
        foreach (var s in Object.FindObjectsByType<UnityEngine.AI.NavMeshSurface>(FindObjectsSortMode.None))
            problems += ReportSurface(report, s.name, s.agentTypeID, s.navMeshData, bakedAgentTypes);
        foreach (var s in Object.FindObjectsByType<Unity.AI.Navigation.NavMeshSurface>(FindObjectsSortMode.None))
            problems += ReportSurface(report, s.name, s.agentTypeID, s.navMeshData, bakedAgentTypes);

        // Terrain trees are not in the bake unless TreeNavBlockers has made a blocker for each trunk.
        var (blockers, trees) = TreeNavBlockers.Counts();
        if (trees > 0)
        {
            report.AppendLine($"Terrain trees with a collider: {trees}; trunk blockers: {blockers}.");
            if (blockers != trees)
                report.AppendLine("  NOTE: trunk blockers do not match the trees; run Lostlight > Map > Create Tree NavMesh Blockers, then re-bake both surfaces.");
        }

        // The Stalker's agent.
        var stalker = Object.FindAnyObjectByType<StalkerMove>();
        if (stalker == null)
        {
            report.AppendLine("No StalkerMove in the scene.");
            Debug.LogWarning(report.ToString());
            return;
        }
        var agent = stalker.GetComponent<NavMeshAgent>();
        int agentType = agent != null ? agent.agentTypeID : 0;
        report.AppendLine($"Stalker agent type: {NavMesh.GetSettingsNameFromID(agentType)} (agent radius {agent?.radius}, height {agent?.height})");
        if (stalkerTypeFound && agentType != stalkerTypeId) { problems++; report.AppendLine($"  PROBLEM: the Stalker's NavMeshAgent does not use the '{StalkerAgentName}' agent type."); }
        if (!bakedAgentTypes.Contains(agentType)) { problems++; report.AppendLine("  PROBLEM: no baked NavMesh surface for the Stalker's agent type."); }

        // Points the Stalker must reach.
        var filter = new NavMeshQueryFilter { agentTypeID = agentType, areaMask = NavMesh.AllAreas };
        bool haveStart = NavMesh.SamplePosition(stalker.transform.position, out NavMeshHit startHit, 3f, filter);
        if (!haveStart) { problems++; report.AppendLine("  PROBLEM: the Stalker is not standing on its NavMesh."); }

        var points = new List<(string label, Transform t)>();
        if (stalker.patrolPoints != null)
            foreach (var p in stalker.patrolPoints) if (p != null) points.Add(("patrol", p));
        var capture = Object.FindAnyObjectByType<CaptureSequence>();
        if (capture != null && capture.inspectorStalkerDestination != null)
            points.Add(("capture: Stalker destination", capture.inspectorStalkerDestination));

        var path = new NavMeshPath();
        foreach (var (label, t) in points)
        {
            string problem = null;
            if (!NavMesh.SamplePosition(t.position, out NavMeshHit hit, 2f, filter))
                problem = "not on the Stalker NavMesh (nothing within 2 m)";
            else if (haveStart && (!NavMesh.CalculatePath(startHit.position, hit.position, filter, path) || path.status != NavMeshPathStatus.PathComplete))
                problem = "not reachable from the Stalker's position";
            if (problem != null) { problems++; report.AppendLine($"  PROBLEM: {label} '{t.name}' at {t.position}: {problem}"); }
        }
        report.AppendLine($"Checked {points.Count} Stalker destinations.");

        // Hiding-spot search points (stage 4e): where the Stalker stands to check a spot. Same rule as
        // StalkerActions.SearchPointFor: searchPoint if set, else the nearest NavMesh point to the centre.
        var spots = Object.FindObjectsByType<HidingSpot>(FindObjectsSortMode.None);
        foreach (var s in spots)
        {
            Vector3 wanted = s.searchPoint != null ? s.searchPoint.position : s.Footprint.center;
            float range = Mathf.Max(s.Footprint.extents.x, s.Footprint.extents.z) + 4f;
            string problem = null;
            if (!NavMesh.SamplePosition(wanted, out NavMeshHit hit, range, filter))
                problem = $"no Stalker NavMesh within {range:0.0} m of its {(s.searchPoint != null ? "search point" : "centre")}";
            else if (haveStart && (!NavMesh.CalculatePath(startHit.position, hit.position, filter, path) || path.status != NavMeshPathStatus.PathComplete))
                problem = "search point not reachable from the Stalker's position";
            if (problem != null) { problems++; report.AppendLine($"  PROBLEM: hiding spot '{s.Id}': {problem}"); }
        }
        report.AppendLine($"Checked {spots.Length} hiding-spot search points.");

        // Ritual (stage 4f): the Stalker is warped onto its point, so it must be on the Stalker NavMesh;
        // candle spots must be reachable for it (it may guard or search them).
        var ritualPoints = new List<(string label, Vector3 pos, float range)>();
        var site = Object.FindAnyObjectByType<RitualSite>(FindObjectsInactive.Include);
        if (site != null)
            ritualPoints.Add(("ritual Stalker point", site.stalkerPoint != null ? site.stalkerPoint.position : site.transform.position, 2f));
        foreach (var c in Object.FindObjectsByType<RitualCandle>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            ritualPoints.Add(($"candle '{c.Id}'", c.transform.position, 4f));
        foreach (var (label, pos, range) in ritualPoints)
        {
            string problem = null;
            if (!NavMesh.SamplePosition(pos, out NavMeshHit hit, range, filter))
                problem = $"no Stalker NavMesh within {range:0} m";
            else if (haveStart && (!NavMesh.CalculatePath(startHit.position, hit.position, filter, path) || path.status != NavMeshPathStatus.PathComplete))
                problem = "not reachable from the Stalker's position";
            if (problem != null) { problems++; report.AppendLine($"  PROBLEM: {label} at {pos}: {problem}"); }
        }
        report.AppendLine($"Checked {ritualPoints.Count} ritual points.");

        // The player's wake point is for the player (humanoid agent), checked against agent type 0.
        if (capture != null && capture.inspectorDragDestination != null)
        {
            var humanFilter = new NavMeshQueryFilter { agentTypeID = 0, areaMask = NavMesh.AllAreas };
            if (!NavMesh.SamplePosition(capture.inspectorDragDestination.position, out _, 2f, humanFilter))
            { problems++; report.AppendLine($"  PROBLEM: capture wake point '{capture.inspectorDragDestination.name}' is not on the humanoid NavMesh."); }
        }

        report.AppendLine(problems == 0 ? "RESULT: OK" : $"RESULT: {problems} problem(s)");
        if (problems == 0) Debug.Log(report.ToString()); else Debug.LogWarning(report.ToString());
    }

    static int ReportSurface(StringBuilder report, string name, int agentTypeId, NavMeshData data, HashSet<int> baked)
    {
        string agentName = NavMesh.GetSettingsNameFromID(agentTypeId);
        string path = data != null ? AssetDatabase.GetAssetPath(data) : "";
        report.AppendLine($"Surface '{name}': agent {agentName}, data {(string.IsNullOrEmpty(path) ? "(not baked)" : path)}");
        if (data == null) { report.AppendLine("  PROBLEM: not baked."); return 1; }
        baked.Add(agentTypeId);
        if (path.Contains("_Recovery")) { report.AppendLine("  PROBLEM: data is stored in a _Recovery folder; press Bake on this surface to save it next to the scene."); return 1; }
        return 0;
    }
}
