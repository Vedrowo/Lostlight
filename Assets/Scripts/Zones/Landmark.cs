using System.Collections.Generic;
using UnityEngine;

// A place on the map a new player would notice and want to look at: a bridge, a tunnel mouth, the truck, a cabin
// (owner, 2026-12-06). Put it on the object (or an empty child placed where it should be seen from afar). Used by
// the player bot (BotSenses): it notices a landmark only when it sees it, then goes to look and remembers it.
// Not a gameplay rule; the Stalker does not read it.
//
// The bot looks at `transform.position` (raised by `sightHeight`) to see it; the point may hang in the air so it is
// easier to see. It goes to the ground below `visitPoint` if set, otherwise below the landmark. Bridges and tunnels
// are crossed: to the other landmark of the same kind under the same parent (a tunnel's other mouth, a bridge's
// other end), else along the landmark's own forward (blue) axis, which should then run along the deck or the
// tunnel; anything else it passes close by and looks at (owner, 2026-12-06).
//
// `lit`: a light that stays on (a lamp at the end of the road; owner, 2026-12-07). The bot sees it from as far as a
// lit guide lamp and things within a few metres of it are lit, but it stays a plain landmark (no candle search
// around it, unlike GuideLamp). With Light components under it, it counts as lit only while one of them is on, and
// is looked at where the first one is.
[ExecuteAlways]
public class Landmark : MonoBehaviour
{
    public enum Kind { Other, Bridge, Tunnel, Building, Vehicle, Clearing }

    [Tooltip("Short unique id used in logs, for example \"bridge_river\". Empty = the object's name.")]
    public string landmarkId = "";
    public Kind kind = Kind.Other;
    [Tooltip("Optional: where to stand to look at it. Empty = the nearest walkable point.")]
    public Transform visitPoint;
    [Tooltip("Height above the object's position the bot looks at to see it (metres).")]
    public float sightHeight = 1.5f;
    [Tooltip("A light that stays on: the player bot sees it from as far as a lit lantern (and things right by it are lit). Stays a normal landmark otherwise.")]
    public bool lit;

    Light[] lights;

    public string Id => string.IsNullOrEmpty(landmarkId) ? name : landmarkId;
    public Vector3 SightPoint => transform.position + Vector3.up * sightHeight;

    // Lit now: `lit` and, if it has lights, one of them on.
    public bool IsLit
    {
        get
        {
            if (!lit) return false;
            if (lights == null) lights = GetComponentsInChildren<Light>(true);
            if (lights.Length == 0) return true;
            foreach (var l in lights) if (l != null && l.enabled && l.gameObject.activeInHierarchy) return true;
            return false;
        }
    }

    // Where its light is seen from: the first light under it, else the sight point.
    public Vector3 LightPoint
    {
        get
        {
            if (lights == null) lights = GetComponentsInChildren<Light>(true);
            return lights.Length > 0 && lights[0] != null ? lights[0].transform.position : SightPoint;
        }
    }
    public Vector3 VisitPosition => visitPoint != null ? visitPoint.position : transform.position;
    public bool Crossed => kind == Kind.Bridge || kind == Kind.Tunnel;
    // The line a lone crossing is crossed along: the flat forward axis.
    public Vector3 CrossAxis { get { Vector3 f = transform.forward; f.y = 0f; return f.sqrMagnitude > 1e-6f ? f.normalized : Vector3.forward; } }

    // The other landmark of the same kind under the same parent (a tunnel's other mouth), or null.
    public Landmark Partner
    {
        get
        {
            if (transform.parent == null) return null;
            foreach (var l in transform.parent.GetComponentsInChildren<Landmark>())
                if (l != this && l.kind == kind && l.transform.parent == transform.parent) return l;
            return null;
        }
    }

    void OnEnable() { lights = null; LandmarkRegistry.Register(this); }
    void OnDisable() => LandmarkRegistry.Unregister(this);

    void OnDrawGizmos()
    {
        Gizmos.color = new Color(1f, 0.55f, 0.1f, 0.9f);
        Gizmos.DrawWireSphere(SightPoint, 1.5f);
        Gizmos.DrawLine(transform.position, SightPoint);
        if (Crossed)
        {
            Vector3 a = CrossAxis * 10f;
            Gizmos.DrawLine(transform.position - a, transform.position + a);   // a lone crossing is crossed along this
        }
        if (visitPoint != null)
        {
            Gizmos.DrawLine(SightPoint, visitPoint.position);
            Gizmos.DrawWireCube(visitPoint.position, Vector3.one * 0.6f);
        }
    }
}

// All enabled landmarks in the loaded scene.
public static class LandmarkRegistry
{
    static readonly List<Landmark> landmarks = new List<Landmark>();
    public static IReadOnlyList<Landmark> All => landmarks;

    public static void Register(Landmark l) { if (!landmarks.Contains(l)) landmarks.Add(l); }
    public static void Unregister(Landmark l) => landmarks.Remove(l);
}
