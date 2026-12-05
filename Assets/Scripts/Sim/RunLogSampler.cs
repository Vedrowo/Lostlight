using UnityEngine;

// Writes a periodic "sample" line with the observable state of the player and the Stalker.
// Created by RunLog.BeginRun and destroyed by RunLog.EndRun. Read-only: it never changes gameplay.
public class RunLogSampler : MonoBehaviour
{
    PlayerMovement player;
    PlayerHiding hiding;
    PlayerHealth playerHealth;
    FlashlightController flashlight;
    StalkerMove stalker;
    SunlightControl sunlight;
    float nextSampleTime;
    string playerZone = "none";
    string stalkerZone = "none";

    void Start()
    {
        player = FindAnyObjectByType<PlayerMovement>();
        playerHealth = FindAnyObjectByType<PlayerHealth>();
        flashlight = FindAnyObjectByType<FlashlightController>();
        stalker = FindAnyObjectByType<StalkerMove>();
        sunlight = FindAnyObjectByType<SunlightControl>();
        nextSampleTime = EpisodeClock.Now;
    }

    void Update()
    {
        if (!RunLog.IsRunActive) return;

        // Zone changes are checked every frame and logged as their own events, before the sample line
        // is built (log lines share one buffer and must not interleave).
        TrackZones();

        if (EpisodeClock.Now < nextSampleTime) return;
        nextSampleTime = EpisodeClock.Now + RunLog.SampleInterval;

        var e = RunLog.Event("sample");

        if (player != null)
        {
            Vector3 v = player.CurrentVelocity;
            e = e.Vec("p_pos", player.transform.position)
                 .Num("p_speed", new Vector2(v.x, v.z).magnitude)
                 .Bool("p_crouch", player.IsCrouching)
                 .Bool("p_sprint", player.IsSprinting)
                 .Num("p_stamina", player.currentStamina)
                 .Num("p_noise", player.NoiseLevel);
            if (player.orientation != null)
                e = e.Num("p_yaw", player.orientation.eulerAngles.y);
        }
        if (playerHealth != null) e = e.Int("p_health", playerHealth.CurrentHealth);
        if (flashlight != null)
        {
            e = e.Bool("p_light", flashlight.IsOn).Num("p_battery", flashlight.BatteryPercent);
            if (flashlight.flashlight != null)
            {
                // Where the light points up or down (degrees, positive is down), for checking the stun (D38).
                float pitch = flashlight.flashlight.transform.eulerAngles.x;
                e = e.Num("p_pitch", pitch > 180f ? pitch - 360f : pitch);
            }
        }
        if (player != null && HidingSpotRegistry.All.Count > 0)
        {
            if (hiding == null) hiding = player.GetComponent<PlayerHiding>();
            if (hiding != null) e = e.Bool("p_hidden", hiding.IsHidden);
        }

        if (RitualSite.Current != null)
            e = e.Int("p_candles", RitualSite.Current.CarriedCount).Int("r_placed", RitualSite.Current.PlacedCount);

        if (stalker != null)
        {
            e = e.Vec("s_pos", stalker.transform.position)
                 .Num("s_yaw", stalker.transform.eulerAngles.y)
                 .Str("s_mode", stalker.ModeName)
                 .Str("s_behaviour", StalkerActionCatalogue.LogName(stalker.Mode))   // D34 mode
                 .Str("s_move", StalkerActionCatalogue.LogName(stalker.CurrentAction))
                 .Bool("s_lit", stalker.LitByFlashlight)
                 .Num("s_stun", stalker.StunProgress);
            if (player != null)
                e = e.Num("dist", Vector3.Distance(stalker.transform.position, player.transform.position));
        }
        if (sunlight != null) e = e.Num("time_of_day", sunlight.timeOfDay);
        if (ZoneRegistry.All.Count > 0) e = e.Str("p_zone", playerZone).Str("s_zone", stalkerZone);

        e.Send();
    }

    // Logs "zone.change" when the player or the Stalker moves into another zone (or out of all zones).
    void TrackZones()
    {
        if (ZoneRegistry.All.Count == 0) return;
        if (player != null) playerZone = TrackZone("player", player.transform.position, playerZone);
        if (stalker != null) stalkerZone = TrackZone("stalker", stalker.transform.position, stalkerZone);
    }

    static string TrackZone(string who, Vector3 position, string previous)
    {
        string current = ZoneRegistry.IdAt(position);
        if (current != previous)
            RunLog.Event("zone.change").Str("who", who).Str("from", previous).Str("to", current).Vec("pos", position).Send();
        return current;
    }
}
