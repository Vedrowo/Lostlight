using UnityEngine;

// Writes a periodic "sample" line with the observable state of the player and the Stalker.
// Created by RunLog.BeginRun and destroyed by RunLog.EndRun. Read-only: it never changes gameplay.
public class RunLogSampler : MonoBehaviour
{
    PlayerMovement player;
    PlayerHealth playerHealth;
    FlashlightController flashlight;
    StalkerMove stalker;
    SunlightControl sunlight;
    float nextSampleTime;

    void Start()
    {
        player = FindAnyObjectByType<PlayerMovement>();
        playerHealth = FindAnyObjectByType<PlayerHealth>();
        flashlight = FindAnyObjectByType<FlashlightController>();
        stalker = FindAnyObjectByType<StalkerMove>();
        sunlight = FindAnyObjectByType<SunlightControl>();
        nextSampleTime = Time.time;
    }

    void Update()
    {
        if (!RunLog.IsRunActive || Time.time < nextSampleTime) return;
        nextSampleTime = Time.time + RunLog.SampleInterval;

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
        if (flashlight != null) e = e.Bool("p_light", flashlight.IsOn);

        if (stalker != null)
        {
            e = e.Vec("s_pos", stalker.transform.position)
                 .Num("s_yaw", stalker.transform.eulerAngles.y)
                 .Str("s_mode", stalker.ModeName);
            if (player != null)
                e = e.Num("dist", Vector3.Distance(stalker.transform.position, player.transform.position));
        }
        if (sunlight != null) e = e.Num("time_of_day", sunlight.timeOfDay);

        e.Send();
    }
}
