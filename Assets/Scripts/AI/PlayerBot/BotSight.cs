using UnityEngine;

// The player bot's sight rules (stage 6a, D47, Documentation/STAGE6_PLAN.md 3.1 and 3.3): how far a person at the
// screen could see something, given the light. A simple model, not a render; all values PROPOSED and tuned by
// watching. Pure functions, so they are tested in EditMode.
//
// - Daylight range follows the sun's elevation (the same elevation SunlightControl's looks follow): DayRange by
//   day, NightRange at night, blended between DuskStartElevation and NightElevation (about 17:40 to 20:00:
//   the sun is at 0 degrees at 18:00 and -30 at 20:00, when full night begins, D41).
// - Inside the flashlight's beam (its real direction and spot angle) things are seen up to BeamRange.
// - Things within LampLitRadius of a lit guide lamp are lit by it: seen up to LampLitRange.
// - A lit lamp itself is a light source: seen up to LampRange by day and LampNightRange at night, blended like the
//   daylight (a lantern glowing in the dark stands out much farther; owner, 2026-12-06).
// Everything also needs a clear line of sight and to be inside the view cone.
public static class BotSight
{
    public const float DayRange = 120f;
    public const float NightRange = 35f;   // was 15 (owner, 2026-12-09: a player sees fairly far at night)
    public const float DuskStartElevation = 5f;     // degrees; about 17:40
    public const float NightElevation = -30f;        // 20:00, the end of the blue hour (D41)
    public const float BeamRange = 45f;
    public const float LampRange = 120f;   // by day (owner, 2026-12-07: 60 m missed the camp lantern clearly in view at 80 to 100 m)
    public const float LampNightRange = 150f;
    public const float LampLitRadius = 10f;
    public const float LampLitRange = 40f;
    // A big dark shape (the truck) is made out as a shape, not recognised, up to this far in the dark (owner,
    // 2026-12-07: at night it walked past the truck 35 m off with its light off); the bot then shines its light on it.
    public const float GlimpseRange = 50f;
    public const float DefaultViewHalfAngle = 55f;   // horizontal; used when there is no camera to read

    // How far daylight alone lets the bot see, from the sun's elevation in degrees.
    public static float DaylightRange(float sunElevation)
    {
        float t = Mathf.InverseLerp(NightElevation, DuskStartElevation, sunElevation);
        t = t * t * (3f - 2f * t);
        return Mathf.Lerp(NightRange, DayRange, t);
    }

    // How far away a lit lamp can be seen, from the sun's elevation: LampRange by day, LampNightRange at night.
    public static float LampVisibleRange(float sunElevation)
    {
        float t = Mathf.InverseLerp(NightElevation, DuskStartElevation, sunElevation);
        t = t * t * (3f - 2f * t);
        return Mathf.Lerp(LampNightRange, LampRange, t);
    }

    // How far away a thing at `target` can be seen: the best of daylight, the beam and a nearby lamp.
    public static float VisibleRange(float sunElevation, bool inBeam, bool nearLitLamp)
    {
        float range = DaylightRange(sunElevation);
        if (inBeam) range = Mathf.Max(range, BeamRange);
        if (nearLitLamp) range = Mathf.Max(range, LampLitRange);
        return range;
    }

    // Inside a cone of half-angle `halfAngle` degrees around `forward` from `eye`.
    public static bool InCone(Vector3 eye, Vector3 forward, Vector3 target, float halfAngle)
    {
        Vector3 to = target - eye;
        if (to.sqrMagnitude < 1e-6f) return true;
        return Vector3.Angle(forward, to) <= halfAngle;
    }

    // Horizontal half-angle of a camera's view, from its vertical field of view and aspect.
    public static float HorizontalHalfAngle(float verticalFov, float aspect)
    {
        if (verticalFov <= 0f || aspect <= 0f) return DefaultViewHalfAngle;
        return Mathf.Atan(Mathf.Tan(verticalFov * 0.5f * Mathf.Deg2Rad) * aspect) * Mathf.Rad2Deg;
    }

    // Nothing in `occluders` between the two points (the end itself is not tested).
    public static bool ClearLine(Vector3 from, Vector3 to, LayerMask occluders)
    {
        Vector3 d = to - from;
        float length = d.magnitude;
        if (length < 0.01f) return true;
        return !Physics.Raycast(from, d / length, length - 0.05f, occluders, QueryTriggerInteraction.Ignore);
    }
}
