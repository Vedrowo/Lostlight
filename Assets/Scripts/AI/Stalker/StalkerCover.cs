using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// Cover for Passive mode (D34): things the Stalker can hide behind while stalking. Built once per scene
// from the map: tree trunks (terrain-painted trees with a collider, and hand-placed trees found by their
// tall vertical capsule colliders) and tall rocks on VisionObstacle. This is map knowledge, like zones; it
// never tells the Stalker where the player is. Queries take the position where the Stalker believes the
// player is (its memory).
public static class StalkerCover
{
    public struct Cover
    {
        public Vector3 Position;   // trunk base or rock centre at ground height
        public float Radius;       // horizontal half-width
        public bool IsTree;
    }

    static readonly List<Cover> covers = new List<Cover>();
    static int builtForScene = -1;

    public static IReadOnlyList<Cover> All
    {
        get
        {
            int scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;
            if (builtForScene != scene) { Build(); builtForScene = scene; }
            return covers;
        }
    }

    // For tests: replace the cover set.
    public static void SetForTests(IEnumerable<Cover> list)
    {
        covers.Clear();
        covers.AddRange(list);
        builtForScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;
    }

    const float MinTrunkHeight = 4f;    // vertical capsules at least this tall are trunks (player and Stalker are shorter)
    const float MinRockHeight = 2f;     // rocks lower than this hide nothing of a 3.5 m figure
    const float MaxRockWidth = 15f;     // larger obstacles (cliffs) are not "a rock to stand behind"

    static void Build()
    {
        covers.Clear();

        // Terrain-painted trees.
        foreach (var terrain in Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None))
        {
            var data = terrain.terrainData;
            if (data == null || data.treeInstanceCount == 0) continue;
            var radii = new float[data.treePrototypes.Length];
            for (int p = 0; p < radii.Length; p++) radii[p] = TrunkRadius(data.treePrototypes[p].prefab);
            for (int i = 0; i < data.treeInstanceCount; i++)
            {
                var tree = data.GetTreeInstance(i);
                float r = tree.prototypeIndex < radii.Length ? radii[tree.prototypeIndex] * tree.widthScale : 0f;
                if (r <= 0f) continue;
                Vector3 pos = Vector3.Scale(tree.position, data.size) + terrain.transform.position;
                pos.y = terrain.SampleHeight(pos) + terrain.transform.position.y;
                covers.Add(new Cover { Position = pos, Radius = r, IsTree = true });
            }
        }

        // Hand-placed trees: tall vertical capsules.
        foreach (var cap in Object.FindObjectsByType<CapsuleCollider>(FindObjectsSortMode.None))
        {
            if (!cap.enabled || cap.isTrigger || cap.direction != 1) continue;
            Vector3 s = cap.transform.lossyScale;
            float height = cap.height * Mathf.Abs(s.y);
            float r = cap.radius * Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.z));
            if (height < MinTrunkHeight || r < 0.2f || r > 3f) continue;
            Vector3 centre = cap.transform.TransformPoint(cap.center);
            Vector3 basePos = centre - Vector3.up * (height * 0.5f);
            covers.Add(new Cover { Position = basePos, Radius = r, IsTree = true });
        }

        // Rocks on VisionObstacle.
        int rockLayer = LayerMask.NameToLayer("VisionObstacle");
        if (rockLayer >= 0)
            foreach (var col in Object.FindObjectsByType<Collider>(FindObjectsSortMode.None))
            {
                if (!col.enabled || col.isTrigger || col.gameObject.layer != rockLayer) continue;
                Bounds b = col.bounds;
                float width = Mathf.Max(b.size.x, b.size.z);
                if (b.size.y < MinRockHeight || width > MaxRockWidth) continue;
                covers.Add(new Cover { Position = new Vector3(b.center.x, b.min.y, b.center.z), Radius = 0.4f * width, IsTree = false });
            }

        // Unity returns scene objects in no guaranteed order; sort so cover choices (and traces) repeat.
        covers.Sort((a, c) =>
        {
            int x = a.Position.x.CompareTo(c.Position.x);
            if (x != 0) return x;
            int z = a.Position.z.CompareTo(c.Position.z);
            return z != 0 ? z : a.Radius.CompareTo(c.Radius);
        });
    }

    // Collider radius of a tree prefab in world metres at scale 1, or 0 if it has none (bushes).
    public static float TrunkRadius(GameObject prefab)
    {
        if (prefab == null) return 0f;
        var col = prefab.GetComponentInChildren<Collider>(true);
        if (col == null) return 0f;
        Vector3 s = col.transform.lossyScale;
        float flat = Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.z));
        switch (col)
        {
            case CapsuleCollider c: return c.radius * flat;
            case SphereCollider c: return c.radius * flat;
            case BoxCollider c: return 0.5f * Mathf.Max(c.size.x * Mathf.Abs(s.x), c.size.z * Mathf.Abs(s.z));
            default: return 0.5f * Mathf.Max(col.bounds.size.x, col.bounds.size.z);
        }
    }

    // Where to stand to keep this cover between the Stalker and a point: right behind it, on the far side.
    public static Vector3 StandPoint(Cover c, Vector3 from, float bodyRadius, float gap)
    {
        Vector3 away = c.Position - from;
        away.y = 0f;
        away = away.sqrMagnitude > 0.01f ? away.normalized : Vector3.forward;
        return c.Position + away * (c.Radius + bodyRadius + gap);
    }

    // Where to stand to peek around this cover at a point: at the trunk's edge, `peekAngle` degrees around
    // from straight behind, on the given side (+1 or -1). Part of the body stays behind the cover while the
    // line of sight past its edge is clear. `clearance` is how far from the cover's centre the Stalker can
    // stand (its NavMesh keeps the agent radius away from trunks).
    public static Vector3 PeekPoint(Cover c, Vector3 from, float clearance, float peekAngle, float side)
    {
        Vector3 away = c.Position - from;
        away.y = 0f;
        away = away.sqrMagnitude > 0.01f ? away.normalized : Vector3.forward;
        Vector3 lateral = new Vector3(-away.z, 0f, away.x) * Mathf.Sign(side);
        float a = peekAngle * Mathf.Deg2Rad;
        return c.Position + (away * Mathf.Cos(a) + lateral * Mathf.Sin(a)) * (c.Radius + clearance);
    }

    // Is there cover (or a hiding spot) within this distance of the position? Used for "the player is in the open".
    public static bool AnyCoverNear(Vector3 position, float radius)
    {
        float r2 = radius * radius;
        foreach (var c in All)
        {
            Vector3 d = c.Position - position; d.y = 0f;
            if (d.sqrMagnitude <= (radius + c.Radius) * (radius + c.Radius)) return true;
        }
        foreach (var spot in HidingSpotRegistry.All)
            if (spot != null && spot.FlatDistance(position) <= radius) return true;
        return false;
    }

    // The best stand point behind cover whose distance from `believedPlayer` is within [minDistance, maxDistance].
    // Lower score is better: the walk from the Stalker, plus a penalty for points in the player's view cone
    // (when the Stalker knows which way the player faces), plus a penalty for long hops across open ground.
    // `preferFar` favours points farther from the player (for withdrawing). Each candidate is checked on the
    // Stalker's NavMesh and must be reachable; at most `maxChecks` are checked.
    // peek: stand at a cover's edge with a clear view of the player (Follow, Watch), checked with a ray from
    // `eyeHeight` to the player's eye height against `sightMask`; otherwise fully behind it (Withdraw).
    public static bool TryFindStandPoint(Vector3 believedPlayer, Vector3 stalkerPos, float minDistance, float maxDistance,
                                         float maxHop, Vector3? playerFacing, float viewHalfAngle, bool preferFar,
                                         float bodyRadius, NavMeshQueryFilter filter, NavMeshPath path, out Vector3 point,
                                         bool peek = false, LayerMask sightMask = default, float eyeHeight = 4f,
                                         int maxChecks = 6)
    {
        point = default;
        var scored = new List<(float score, Vector3 p)>();
        foreach (var c in All)
        {
            if (peek)
            {
                // Both sides; the nearer one to the Stalker usually wins through the hop length.
                Score(scored, PeekPoint(c, believedPlayer, bodyRadius + 0.05f, PeekAngle, 1f), believedPlayer, stalkerPos, minDistance, maxDistance, maxHop, playerFacing, viewHalfAngle, preferFar);
                Score(scored, PeekPoint(c, believedPlayer, bodyRadius + 0.05f, PeekAngle, -1f), believedPlayer, stalkerPos, minDistance, maxDistance, maxHop, playerFacing, viewHalfAngle, preferFar);
            }
            else
                Score(scored, StandPoint(c, believedPlayer, bodyRadius, 0.3f), believedPlayer, stalkerPos, minDistance, maxDistance, maxHop, playerFacing, viewHalfAngle, preferFar);
        }
        // Stable order for equal scores (List.Sort is not stable): by score, then by position.
        scored.Sort((a, b) =>
        {
            int c = a.score.CompareTo(b.score);
            if (c != 0) return c;
            c = a.p.x.CompareTo(b.p.x);
            return c != 0 ? c : a.p.z.CompareTo(b.p.z);
        });

        int checks = 0;
        foreach (var (_, stand) in scored)
        {
            if (checks++ >= maxChecks) break;
            if (!NavMesh.SamplePosition(stand, out NavMeshHit hit, 1.5f, filter)) continue;
            if (peek)
            {
                Vector3 eye = hit.position + Vector3.up * eyeHeight;
                Vector3 target = believedPlayer + Vector3.up * 0.7f;
                Vector3 d = target - eye;
                if (Physics.Raycast(eye, d.normalized, d.magnitude, sightMask, QueryTriggerInteraction.Ignore)) continue;
            }
            if (!NavMesh.CalculatePath(stalkerPos, hit.position, filter, path) || path.status != NavMeshPathStatus.PathComplete) continue;
            point = hit.position;
            return true;
        }
        return false;
    }

    // How far around a trunk from straight behind it peeks (degrees). About a third of its body stays hidden.
    const float PeekAngle = 35f;

    static void Score(List<(float, Vector3)> scored, Vector3 stand, Vector3 believedPlayer, Vector3 stalkerPos, float minDistance,
                      float maxDistance, float maxHop, Vector3? playerFacing, float viewHalfAngle, bool preferFar)
    {
        {
            Vector3 fromPlayer = stand - believedPlayer; fromPlayer.y = 0f;
            float d = fromPlayer.magnitude;
            if (d < minDistance || d > maxDistance) return;
            Vector3 hopV = stand - stalkerPos; hopV.y = 0f;
            float hop = hopV.magnitude;
            float score = hop;
            if (hop > maxHop) score += (hop - maxHop) * 2f;
            if (playerFacing.HasValue)
            {
                Vector3 f = playerFacing.Value; f.y = 0f;
                if (f.sqrMagnitude > 0.01f && Vector3.Angle(f, fromPlayer) < viewHalfAngle) score += 40f;
            }
            if (preferFar) score -= d * 1.5f;
            scored.Add((score, stand));
        }
    }
}
