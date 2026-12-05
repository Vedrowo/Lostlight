using UnityEngine;
using UnityEngine.AI;

// A throwaway player for stage 5 (roadmap stage 5c, Documentation/STAGE5_PLAN.md 3.6): walks between random
// points on the walkable NavMesh and sprints away when it hears the Stalker close. Not the Player AI (stage 6);
// just enough to make training episodes vary and end in different ways.
//
// It drives the player only through its input frame (move, look, sprint), like a human (D19). It knows its own
// body (position and facing) and hears the Stalker through NoiseHearing, the same hearing rules the Stalker uses
// (D22); it never reads where the Stalker is. Its choices come from its own random generator, seeded per episode.
public class WanderInputSource : IPlayerInputSource
{
    public string Kind => "wander";

    // PROPOSED values.
    public float minLeg = 20f, maxLeg = 80f;      // distance to the next wander point, metres
    public float turnSpeed = 240f;                 // degrees per second
    public float fleeHearingDistance = 40f;        // a Stalker noise closer than this makes it run
    public float fleeTime = 6f;                    // seconds of running after such a noise
    public float fleeDistance = 60f;               // how far away from the noise it runs
    public float repathInterval = 2f;
    public float stuckTime = 3f;                   // no progress for this long: choose a new point

    readonly PlayerMovement body;
    readonly Transform view;
    readonly NoiseHearing hearing;
    readonly NavMeshPath path = new NavMeshPath();
    static readonly NavMeshQueryFilter Humanoid = new NavMeshQueryFilter { agentTypeID = 0, areaMask = NavMesh.AllAreas };

    System.Random rng = new System.Random(1);
    Vector3 goal;
    bool hasGoal;
    int corner;
    float nextRepath, fleeUntil, progressCheckAt;
    Vector3 progressFrom;

    public WanderInputSource(PlayerMovement body)
    {
        this.body = body;
        view = body.orientation != null ? body.orientation : body.transform;
        int occluders = LayerMask.GetMask("WhatIsGround", "VisionObstacle");
        hearing = new NoiseHearing(() => body.SightEyePoint, () => occluders, () => 1f, NoiseSource.Stalker);
        hearing.StartListening();
        EpisodeManager.EpisodeStarted += OnEpisodeStarted;
    }

    // A new episode: new random choices from the episode's seed, nothing remembered.
    void OnEpisodeStarted(EpisodeInfo episode)
    {
        rng = new System.Random(unchecked(episode.Seed * 31 + 977));
        hasGoal = false;
        fleeUntil = 0f;
        hearing.StopListening();
        hearing.StartListening();
    }

    public PlayerInputFrame ReadFrame()
    {
        var frame = new PlayerInputFrame();
        if (body == null) return frame;
        float now = EpisodeClock.Now;
        Vector3 position = body.transform.position;

        // Run from a close Stalker noise.
        if (hearing.TryConsume(now, 0.5f, out NoiseHearing.Heard heard) && heard.Distance < fleeHearingDistance)
        {
            Vector3 away = position - heard.Noise.Position;
            away.y = 0f;
            if (away.sqrMagnitude < 0.01f) away = -view.forward;
            SetGoal(position + away.normalized * fleeDistance, now);
            fleeUntil = now + fleeTime;
        }

        if (!hasGoal || ReachedGoal(position)) ChooseWanderGoal(position, now);
        if (now >= nextRepath) Repath(position, now);
        if (now >= progressCheckAt)
        {
            Vector3 moved = position - progressFrom;
            moved.y = 0f;
            if (moved.magnitude < 1f) ChooseWanderGoal(position, now);   // stuck
            progressFrom = position;
            progressCheckAt = now + stuckTime;
        }

        // Steer towards the next path corner by turning the view, then walk forward.
        Vector3 target = NextCorner(position);
        Vector3 to = target - position;
        to.y = 0f;
        if (to.sqrMagnitude > 0.01f)
        {
            Vector3 forward = view.forward;
            forward.y = 0f;
            float delta = Vector3.SignedAngle(forward, to, Vector3.up);
            float maxTurn = turnSpeed * Time.deltaTime;
            frame.Look = new Vector2(Mathf.Clamp(delta, -maxTurn, maxTurn), 0f);
            frame.Move = new Vector2(0f, Mathf.Abs(delta) < 60f ? 1f : 0.3f);
        }
        frame.Sprint = now < fleeUntil;
        return frame;
    }

    void ChooseWanderGoal(Vector3 position, float now)
    {
        for (int i = 0; i < 20; i++)
        {
            float angle = (float)(rng.NextDouble() * 360.0);
            float distance = minLeg + (float)rng.NextDouble() * (maxLeg - minLeg);
            Vector3 p = position + Quaternion.Euler(0f, angle, 0f) * Vector3.forward * distance;
            if (NavMesh.SamplePosition(p, out NavMeshHit hit, 10f, Humanoid))
            {
                SetGoal(hit.position, now);
                return;
            }
        }
        hasGoal = false;
    }

    void SetGoal(Vector3 point, float now)
    {
        if (NavMesh.SamplePosition(point, out NavMeshHit hit, 10f, Humanoid)) point = hit.position;
        goal = point;
        hasGoal = true;
        nextRepath = now;   // path on this frame
    }

    void Repath(Vector3 position, float now)
    {
        nextRepath = now + repathInterval;
        corner = 0;
        if (!hasGoal || !NavMesh.SamplePosition(position, out NavMeshHit from, 3f, Humanoid) ||
            !NavMesh.CalculatePath(from.position, goal, Humanoid, path) || path.status == NavMeshPathStatus.PathInvalid)
            path.ClearCorners();
    }

    Vector3 NextCorner(Vector3 position)
    {
        var corners = path.corners;
        while (corner < corners.Length)
        {
            Vector3 d = corners[corner] - position;
            d.y = 0f;
            if (d.magnitude > 1.5f) return corners[corner];
            corner++;
        }
        return hasGoal ? goal : position;
    }

    bool ReachedGoal(Vector3 position)
    {
        Vector3 d = goal - position;
        d.y = 0f;
        return d.magnitude < 2f;
    }
}
