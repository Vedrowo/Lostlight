using System.Collections.Generic;
using UnityEngine;

// A place the player can hide in (stage 4e, D31), for example a bush. Put it on the bush object.
// The player is hidden while crouching inside the footprint with the flashlight off (PlayerHiding).
//
// The footprint is the box around the object's renderers seen from above, shrunk by footprintScale so the
// player has to be properly inside. There is deliberately no collider: a trigger would be hit by the
// unmasked ground rays in CaptureSequence (the same reason zones have none).
//
// The Stalker checks a spot by walking to its search point: searchPoint if set, otherwise the nearest
// point on its NavMesh to the footprint centre (StalkerActions.SearchPointFor).
[ExecuteAlways]
public class HidingSpot : MonoBehaviour
{
    [Tooltip("Short unique id used in logs, for example \"bush_camp\". Empty = the object's name.")]
    public string spotId = "";
    [Tooltip("Share of the renderers' width and depth that counts as inside (0.8 = the middle 80 %).")]
    [Range(0.3f, 1.2f)] public float footprintScale = 0.8f;
    [Tooltip("Optional: where the Stalker stands to check this spot. Empty = the nearest NavMesh point to the centre.")]
    public Transform searchPoint;

    public string Id => string.IsNullOrEmpty(spotId) ? name : spotId;

    Bounds footprint;
    bool hasFootprint;

    // The hiding area in world space (axis-aligned). Recomputed in the Editor so gizmos follow edits.
    public Bounds Footprint
    {
        get
        {
            if (!hasFootprint || !Application.isPlaying) RecalculateFootprint();
            return footprint;
        }
    }

    public void RecalculateFootprint()
    {
        var renderers = GetComponentsInChildren<Renderer>();
        Bounds b = new Bounds(transform.position, Vector3.one * 2f);
        bool any = false;
        foreach (var r in renderers)
        {
            if (r == null || r is ParticleSystemRenderer) continue;
            if (!any) { b = r.bounds; any = true; }
            else b.Encapsulate(r.bounds);
        }
        Vector3 size = b.size;
        size.x *= footprintScale;
        size.z *= footprintScale;
        footprint = new Bounds(b.center, size);
        hasFootprint = true;
    }

    // Are the player's feet inside? Feet may be up to 1 m below the renderers (bushes sink into the ground).
    public bool Contains(Vector3 feet)
    {
        Bounds b = Footprint;
        return feet.x >= b.min.x && feet.x <= b.max.x
            && feet.z >= b.min.z && feet.z <= b.max.z
            && feet.y >= b.min.y - 1f && feet.y <= b.max.y;
    }

    // Horizontal distance from the point to the footprint; 0 inside.
    public float FlatDistance(Vector3 point)
    {
        Bounds b = Footprint;
        float dx = Mathf.Max(0f, Mathf.Max(b.min.x - point.x, point.x - b.max.x));
        float dz = Mathf.Max(0f, Mathf.Max(b.min.z - point.z, point.z - b.max.z));
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    void OnEnable()
    {
        hasFootprint = false;
        HidingSpotRegistry.Register(this);
    }

    void OnDisable() => HidingSpotRegistry.Unregister(this);

    void OnDrawGizmos() => DrawFootprint(0.1f);
    void OnDrawGizmosSelected()
    {
        DrawFootprint(0.3f);
        if (searchPoint != null)
        {
            Gizmos.color = new Color(1f, 0.3f, 0.2f, 1f);
            Gizmos.DrawWireSphere(searchPoint.position, 0.5f);
        }
    }

    void DrawFootprint(float fillAlpha)
    {
        Bounds b = Footprint;
        Gizmos.color = new Color(0.3f, 1f, 0.4f, fillAlpha);
        Gizmos.DrawCube(b.center, b.size);
        Gizmos.color = new Color(0.3f, 1f, 0.4f, 1f);
        Gizmos.DrawWireCube(b.center, b.size);
    }
}

// All enabled hiding spots in the loaded scene.
public static class HidingSpotRegistry
{
    static readonly List<HidingSpot> spots = new List<HidingSpot>();
    public static IReadOnlyList<HidingSpot> All => spots;

    public static void Register(HidingSpot s) { if (!spots.Contains(s)) spots.Add(s); }
    public static void Unregister(HidingSpot s) => spots.Remove(s);

    // The spot whose footprint contains the feet position, or null.
    public static HidingSpot SpotAt(Vector3 feet)
    {
        for (int i = 0; i < spots.Count; i++)
            if (spots[i] != null && spots[i].Contains(feet)) return spots[i];
        return null;
    }
}
