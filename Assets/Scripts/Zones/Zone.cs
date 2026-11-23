using System.Collections.Generic;
using UnityEngine;

// What kind of place a zone is. Free to combine; used by AI and logs, not by gameplay rules.
[System.Flags]
public enum ZoneTags
{
    None = 0,
    Open = 1 << 0,
    Forest = 1 << 1,
    Camp = 1 << 2,
    Lair = 1 << 3,
    Ritual = 1 << 4,
    HidingCluster = 1 << 5,
    Path = 1 << 6,
    Edge = 1 << 7
}

// A named area of the map (stage 4d, D21). Place it on an empty GameObject: the object's position,
// rotation around Y and scale X/Z define a box seen from above; height is ignored, so a zone is a
// vertical column that follows the terrain. There is no collider (a trigger would be hit by the
// unmasked ground rays in CaptureSequence).
//
// Zones label space for logging, for the Stalker's memory and action targets, and for the Player AI's
// map knowledge. They never tell an AI where the other character is.
[ExecuteAlways]
public class Zone : MonoBehaviour
{
    [Tooltip("Short unique id used in logs and by the AI, for example \"camp\" or \"north_woods\".")]
    public string zoneId = "";
    public string displayName = "";
    public ZoneTags tags = ZoneTags.None;
    public Color gizmoColor = new Color(0.2f, 0.8f, 1f, 1f);

    public string Id => string.IsNullOrEmpty(zoneId) ? name : zoneId;

    // Footprint in world metres (scale X and Z).
    public Vector2 Size => new Vector2(Mathf.Abs(transform.lossyScale.x), Mathf.Abs(transform.lossyScale.z));
    public float Area => Size.x * Size.y;

    void OnEnable() => ZoneRegistry.Register(this);
    void OnDisable() => ZoneRegistry.Unregister(this);

    // Is the point inside the footprint (height ignored)?
    public bool Contains(Vector3 worldPoint)
    {
        Vector3 local = ToFlatLocal(worldPoint);
        Vector2 half = Size * 0.5f;
        return Mathf.Abs(local.x) <= half.x && Mathf.Abs(local.z) <= half.y;
    }

    // Horizontal distance from the point to the footprint; 0 inside.
    public float FlatDistance(Vector3 worldPoint)
    {
        Vector3 local = ToFlatLocal(worldPoint);
        Vector2 half = Size * 0.5f;
        float dx = Mathf.Max(0f, Mathf.Abs(local.x) - half.x);
        float dz = Mathf.Max(0f, Mathf.Abs(local.z) - half.y);
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    // Offset from the zone centre in the zone's own horizontal axes, in metres (rotation around Y only).
    Vector3 ToFlatLocal(Vector3 worldPoint)
    {
        Vector3 d = worldPoint - transform.position;
        d.y = 0f;
        return Quaternion.Inverse(Quaternion.Euler(0f, transform.eulerAngles.y, 0f)) * d;
    }

    void OnDrawGizmos() => DrawBox(0.12f);
    void OnDrawGizmosSelected() => DrawBox(0.3f);

    void DrawBox(float fillAlpha)
    {
        float height = Mathf.Max(2f, Mathf.Abs(transform.lossyScale.y));
        Gizmos.matrix = Matrix4x4.TRS(transform.position, Quaternion.Euler(0f, transform.eulerAngles.y, 0f),
                                      new Vector3(Size.x, height, Size.y));
        Color c = gizmoColor;
        Gizmos.color = new Color(c.r, c.g, c.b, fillAlpha);
        Gizmos.DrawCube(Vector3.zero, Vector3.one);
        Gizmos.color = new Color(c.r, c.g, c.b, 1f);
        Gizmos.DrawWireCube(Vector3.zero, Vector3.one);
        Gizmos.matrix = Matrix4x4.identity;
    }
}

// All enabled zones in the loaded scene, and point lookups.
public static class ZoneRegistry
{
    static readonly List<Zone> zones = new List<Zone>();
    public static IReadOnlyList<Zone> All => zones;

    public static void Register(Zone z) { if (!zones.Contains(z)) zones.Add(z); }
    public static void Unregister(Zone z) => zones.Remove(z);

    // The zone containing the point; if zones overlap, the smallest one. Null if in none.
    public static Zone ZoneAt(Vector3 worldPoint) => ZoneAt(worldPoint, zones);

    public static Zone ZoneAt(Vector3 worldPoint, IReadOnlyList<Zone> candidates)
    {
        Zone best = null;
        for (int i = 0; i < candidates.Count; i++)
        {
            var z = candidates[i];
            if (z == null || !z.Contains(worldPoint)) continue;
            if (best == null || z.Area < best.Area) best = z;
        }
        return best;
    }

    // The zone whose footprint is horizontally closest (the containing one if any). Null if no zones.
    public static Zone Nearest(Vector3 worldPoint, IReadOnlyList<Zone> candidates)
    {
        Zone inside = ZoneAt(worldPoint, candidates);
        if (inside != null) return inside;
        Zone best = null;
        float bestDistance = float.MaxValue;
        for (int i = 0; i < candidates.Count; i++)
        {
            var z = candidates[i];
            if (z == null) continue;
            float d = z.FlatDistance(worldPoint);
            if (d < bestDistance) { best = z; bestDistance = d; }
        }
        return best;
    }

    public static Zone Nearest(Vector3 worldPoint) => Nearest(worldPoint, zones);

    // Id for logs: the zone's id, or "none" outside all zones.
    public static string IdAt(Vector3 worldPoint)
    {
        var z = ZoneAt(worldPoint);
        return z != null ? z.Id : "none";
    }
}
