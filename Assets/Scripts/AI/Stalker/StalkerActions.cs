using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// Action layer: carries out what the brain and the state layer ask for.
// Movement (NavMeshAgent), the attack, and presentation (animator, footsteps, scream, prompt).
// Coroutines run on the StalkerMove component, as before.
public class StalkerActions
{
    readonly StalkerMove owner;
    readonly StalkerPerception perception;
    readonly StalkerMemory memory;
    readonly StalkerState state;

    NavMeshAgent agent;
    float searchTimer;
    float stepTimer;
    AudioListener listener;
    float screamBaseVolume = -1f;

    // Set by the brain each frame it creeps (2026-11-27): very quiet footsteps and an occasional snap or rustle.
    public bool Creeping;
    readonly System.Random creepRng = new System.Random(0x4c33);   // own generator: other random choices are not shifted
    float nextCreepSoundTime = -1f;

    // Patrol by area (stage 4g, D27).
    List<PatrolArea> patrolAreas;
    readonly List<Vector3> patrolQueue = new List<Vector3>();
    int lastPatrolFrame = -10;
    bool patrolLegIssued;
    float patrolLegDeadline;

    public StalkerActions(StalkerMove owner, StalkerPerception perception, StalkerMemory memory, StalkerState state)
    {
        this.owner = owner;
        this.perception = perception;
        this.memory = memory;
        this.state = state;
    }

    // Same agent setup as the original StalkerMove.Start.
    public void Initialize()
    {
        agent = owner.GetComponent<NavMeshAgent>();
        if (agent == null)
            agent = owner.gameObject.AddComponent<NavMeshAgent>();

        agent.speed = owner.patrolSpeed;
        agent.acceleration = 8f;
        agent.angularSpeed = 300f;
        agent.stoppingDistance = 1f;
        agent.updateRotation = true;

        ResetPatrolRoute();
        state.LastAttackTime = -999f;

        EnsureBody();

        if (owner.animator == null)
            owner.animator = owner.GetComponent<Animator>() ?? owner.GetComponentInChildren<Animator>();
    }

    // Gives the Stalker a solid body so the player cannot walk through it (owner request, 2026-11-13).
    // Only added when the Stalker has no collider, so a collider placed in the scene takes precedence.
    // Stays on the Stalker's own layer (Default), which no sight, flashlight or ground ray tests.
    void EnsureBody()
    {
        if (owner.GetComponentInChildren<Collider>() != null) return;

        Vector3 scale = owner.transform.lossyScale;
        float sxz = Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z), 0.0001f);
        float sy = Mathf.Max(Mathf.Abs(scale.y), 0.0001f);

        // Keep the body small enough that the attack range (centre to centre) can still be reached
        // with the player's 0.5 m capsule pressed against it.
        // Since D38 the body scales with the Stalker (bodyRadius and bodyHeight are at scale 1).
        float maxRadius = Mathf.Max(0.1f, owner.attackTriggerRange - 0.5f - 0.2f);
        float radius = Mathf.Min(owner.bodyRadius * sxz, maxRadius);
        float height = Mathf.Max(owner.bodyHeight * sy, radius * 2f);

        var capsule = owner.gameObject.AddComponent<CapsuleCollider>();
        capsule.direction = 1;
        capsule.radius = radius / sxz;
        capsule.height = height / sy;
        capsule.center = new Vector3(0f, height * 0.5f / sy, 0f);

        // A moving collider driven by the NavMeshAgent: kinematic, no gravity.
        if (owner.GetComponent<Rigidbody>() == null)
        {
            var body = owner.gameObject.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
        }
    }

    // ---------- Movement ----------

    // Run at the target, leading it by its velocity.
    // (The original DoChase also had a branch for a null target; it could not run, since a chase step
    // only happens with a target, and it was removed in stage 2.)
    // Since D36: slower (chaseSpeed) but with strong acceleration and turning, so it does not overshoot;
    // close up it runs straight at the player, farther away it leads their movement by at most maxLeadTime.
    public void ChaseStep(Transform target)
    {
        HuntSteering();
        agent.isStopped = false;

        Vector3 targetVelocity = perception.TargetVelocity(target);

        float dist = Vector3.Distance(owner.transform.position, target.position);
        float predictionTime = dist <= owner.closePursuitRange
            ? 0f
            : Mathf.Clamp(dist / (agent.speed + targetVelocity.magnitude + 0.1f), 0.05f, owner.maxLeadTime);
        Vector3 predictedPosition = target.position + targetVelocity * predictionTime;

        NavMeshHit hit;
        Vector3 navDestination = target.position;
        var filter = StalkerNavFilter;
        if (NavMesh.SamplePosition(predictedPosition, out hit, 2f, filter))
            navDestination = hit.position;
        else if (NavMesh.SamplePosition(target.position, out hit, 2f, filter))
            navDestination = hit.position;

        // Close up the destination follows the player every frame, as before. Farther away a new path is asked for
        // only when the old one is done and the destination has moved: a long path takes the NavMesh more than a
        // frame, and asking again every frame threw each one away unfinished, so the Stalker stood jittering
        // (owner's run 2026-12-09: three minutes on one spot in an endgame chase from 270 m).
        float tolerance = dist <= owner.closePursuitRange ? 0f : Mathf.Max(1f, dist * repathShare);
        RequestPath(navDestination, tolerance);
    }

    // Share of the distance the destination may move before a new path is asked for (see ChaseStep).
    const float repathShare = 0.05f;

    // Gives the agent a path to `destination` unless it already has one to within `tolerance` of it (2026-12-09,
    // as in ChaseStep). The path is worked out at once (NavMesh.CalculatePath) instead of by the agent: the
    // agent's own requests stayed pending for 5 s and more on long paths (35 `stalker.stuck` in 10 headless
    // episodes, all pending), and it stood still meanwhile.
    void RequestPath(Vector3 destination, float tolerance)
    {
        destination = OnStalkerMesh(destination);
        // Compared with the destination asked for, not agent.destination: when the agent had to work the path out
        // itself (an unreachable destination), its destination is the nearest reachable point, so the comparison
        // always failed and the path was thrown away every frame; the agent then jumped metres per frame on the
        // spot (owner's play-test 2026-12-12: the endgame Stalker bouncing in the west tunnel after a catch, and
        // the stuck chases at the camp). Such a path is kept until the destination moves at least a metre.
        if (agent.hasPath || agent.pathPending)
        {
            float keep = requestedByAgent ? Mathf.Max(1f, tolerance) : tolerance;
            // (At the end of a partial path short of it, worked out again from there: a long path can come back
            // partial, and it then stood at its end; 2026-12-12, 36 s still in an endgame chase from 400 m.)
            bool partialEnd = !agent.pathPending && agent.pathStatus == NavMeshPathStatus.PathPartial
                              && agent.remainingDistance <= agent.stoppingDistance + 1.5f
                              && FlatDistance(owner.transform.position, destination) > 5f;
            if (!partialEnd && hasRequested && (requestedDestination - destination).sqrMagnitude <= keep * keep) return;
        }
        SetPathNow(destination);
    }

    static float FlatDistance(Vector3 a, Vector3 b) { a.y = 0f; b.y = 0f; return Vector3.Distance(a, b); }

    Vector3 requestedDestination;
    bool hasRequested, requestedByAgent;

    readonly NavMeshPath movePath = new NavMeshPath();

    // The nearest point on the Stalker's NavMesh within 6 m: a heard noise or a tracking guess can lie off it, and
    // CalculatePath then fails (3 of the stuck follows on 2026-12-09 fell back to the agent's slow request).
    Vector3 OnStalkerMesh(Vector3 point)
        => NavMesh.SamplePosition(point, out NavMeshHit near, 6f, StalkerNavFilter) ? near.position : point;

    // A path worked out now and handed to the agent; the agent's own request only if there is none.
    void SetPathNow(Vector3 destination)
    {
        requestedDestination = destination;
        hasRequested = true;
        requestedByAgent = false;
        // From the agent's place on the mesh: a start a little off it made CalculatePath fail (2026-12-12).
        Vector3 start = NavMesh.SamplePosition(agent.nextPosition, out NavMeshHit onMesh, 2f, StalkerNavFilter) ? onMesh.position : agent.nextPosition;
        if (NavMesh.CalculatePath(start, destination, StalkerNavFilter, movePath)
            && movePath.status != NavMeshPathStatus.PathInvalid && movePath.corners.Length > 0
            && agent.SetPath(movePath))
            return;
        requestedByAgent = true;
        agent.SetDestination(destination);
    }

    // Run at chase speed to a position (the last known position when the player is not sensed).
    public void RunTo(Vector3 position)
    {
        HuntSteering();
        agent.isStopped = false;
        RequestPath(position, 0.5f);
    }

    // The nearest point on the Stalker's NavMesh within 4 m of a wanted point (the stun evade's flank point).
    public bool TryNavPoint(Vector3 wanted, out Vector3 point)
    {
        point = wanted;
        if (!NavMesh.SamplePosition(wanted, out NavMeshHit hit, 4f, StalkerNavFilter)) return false;
        point = hit.position;
        return true;
    }

    // Hunt movement (D36): chase speed, strong acceleration and turning, braking at the destination.
    void HuntSteering()
    {
        agent.updateRotation = true;
        agent.speed = owner.chaseSpeed;
        agent.acceleration = owner.chaseAcceleration;
        agent.angularSpeed = owner.chaseTurnSpeed;
        agent.autoBraking = true;
    }

    // Between swings (D38): back off to `distance` from the player and face them, instead of pressing in.
    public void KeepDistance(Vector3 player, float distance)
    {
        agent.speed = owner.backoffSpeed;
        agent.acceleration = owner.chaseAcceleration;
        agent.updateRotation = false;
        agent.isStopped = false;
        Vector3 away = owner.transform.position - player; away.y = 0f;
        if (away.sqrMagnitude < 0.01f) away = -owner.transform.forward;
        Vector3 point = player + away.normalized * distance;
        if (NavMesh.SamplePosition(point, out NavMeshHit hit, 2f, StalkerNavFilter)) point = hit.position;
        hasRequested = false; agent.SetDestination(point);
        Vector3 face = player - owner.transform.position; face.y = 0f;
        if (face.sqrMagnitude > 0.01f)
            owner.transform.rotation = Quaternion.RotateTowards(owner.transform.rotation, Quaternion.LookRotation(face), owner.chaseTurnSpeed * Time.deltaTime);
    }

    // Calm movement (patrol, search, stalking): the original acceleration and turning.
    void CalmSteering(float speed)
    {
        agent.updateRotation = true;
        agent.speed = speed;
        agent.acceleration = 8f;
        agent.angularSpeed = 300f;
    }

    // Walk to random points around the last known position.
    public void SearchStep() => SearchStep(memory.LastSeenPosition);

    // Walk to random points around a centre (the last known position, or a tracking guess).
    public void SearchStep(Vector3 centre) => SearchStep(centre, owner.searchRadius);

    // The same with a given radius (the Neutral search, D43, covers a wider area).
    public void SearchStep(Vector3 centre, float radius)
    {
        CalmSteering(owner.searchSpeed);

        searchTimer += Time.deltaTime;
        if (searchTimer >= owner.searchPointInterval || (!agent.hasPath && !agent.pathPending))
        {
            searchTimer = 0f;
            // Points on the Stalker's own NavMesh that it can walk to, so in a tunnel it does not pick a
            // spot on the ground above or one that only the player fits through.
            var filter = StalkerNavFilter;
            for (int i = 0; i < 10; i++)
            {
                Vector3 rand = centre + Random.insideUnitSphere * radius;
                NavMeshHit hit;
                if (NavMesh.SamplePosition(rand, out hit, 4f, filter)
                    && NavMesh.CalculatePath(agent.nextPosition, hit.position, filter, searchPath)
                    && searchPath.status == NavMeshPathStatus.PathComplete)
                {
                    hasRequested = false; agent.SetDestination(hit.position);
                    break;
                }
            }
        }
    }

    public void ResetSearchTimer() => searchTimer = 0f;

    // ---------- Stuck check (log only, 2026-12-09) ----------

    // Logs `stalker.stuck` once when it has somewhere to go but has stayed within stuckRadius for stuckTime
    // seconds; `stalker.unstuck` when it gets away. Changes nothing in what it does.
    const float stuckTime = 5f, stuckRadius = 1.5f;
    Vector3 stuckAnchor;
    float stuckSince = float.NegativeInfinity;
    bool stuckLogged;
    int lastWatchFrame = -10;

    public void WatchStuck(string move)
    {
        if (agent == null || !agent.enabled) return;
        float now = EpisodeClock.Now;
        Vector3 here = owner.transform.position;
        bool wantsToMove = !agent.isStopped
                           && (agent.pathPending || (agent.hasPath && agent.remainingDistance > agent.stoppingDistance + 1f)
                               // standing at the end of a partial path, far from where it was sent (2026-12-12)
                               || (agent.hasPath && agent.pathStatus == NavMeshPathStatus.PathPartial && hasRequested
                                   && FlatDistance(here, requestedDestination) > owner.unstickGoalDistance));
        // (A frame without a path, while it jumps about, does not count as standing still on purpose.)
        if (wantsToMove) { lastWantedMoveAt = now; TryUnstick(here, now, move); }
        else if (now - lastWantedMoveAt > 1f) unstickSince = float.NegativeInfinity;
        Vector3 moved = here - stuckAnchor; moved.y = 0f;
        // (Not called while stunned or exorcised: a stun is not being stuck. 18 of 23 on 2026-12-09 were stuns.)
        bool resumed = Time.frameCount - lastWatchFrame > 1;
        lastWatchFrame = Time.frameCount;
        if (resumed) stuckLogged = false;
        if (resumed || !wantsToMove || float.IsNegativeInfinity(stuckSince) || moved.sqrMagnitude > stuckRadius * stuckRadius)
        {
            if (stuckLogged)
                RunLog.Event("stalker.unstuck").Vec("s_pos", here).Num("stuck_for", now - stuckSince).Send();
            stuckAnchor = here;
            stuckSince = now;
            stuckLogged = false;
            return;
        }
        if (stuckLogged || now - stuckSince < stuckTime) return;
        stuckLogged = true;
        RunLog.Event("stalker.stuck").Str("move", move).Vec("s_pos", here).Vec("destination", agent.destination)
            .Bool("pending", agent.pathPending).Str("path", agent.pathStatus.ToString().ToLowerInvariant())
            .Num("remaining", agent.pathPending ? -1f : agent.remainingDistance).Send();
    }

    // ---------- Unstick (owner, 2026-12-12) ----------

    // A game rule, not a decision: when it has somewhere more than unstickGoalDistance away but has stayed within
    // unstickRadius of one place for unstickTime (standing, or jumping about on a bad patch of NavMesh: the west
    // tunnel and the camp), it is moved a short way along its path, or else to a nearby NavMesh point, preferably
    // one the player cannot see, and its path is worked out again to the same destination (`stalker.unstick`).
    // Owner: "teleport him away from that spot slightly ... since I can't go over every single spot".
    Vector3 unstickAnchor;
    float unstickSince = float.NegativeInfinity;
    int lastUnstickFrame = -10;
    float lastWantedMoveAt = float.NegativeInfinity;
    Vector3 progressDestination, wideAnchor;
    float bestDestDistance, progressSince;
    float lastUnstickAt = float.NegativeInfinity;
    int unstickRepeats;
    readonly NavMeshPath unstickPath = new NavMeshPath();

    void TryUnstick(Vector3 here, float now, string move)
    {
        bool resumed = Time.frameCount - lastUnstickFrame > 30;
        lastUnstickFrame = Time.frameCount;
        Vector3 dest = hasRequested ? requestedDestination : agent.destination;
        Vector3 toDest = dest - here; toDest.y = 0f;
        Vector3 destMoved = dest - progressDestination; destMoved.y = 0f;
        // Stuck either way: staying near one place, or (jumping about over more than that) not getting closer to a
        // destination that stays put.
        if (resumed || float.IsNegativeInfinity(unstickSince) || toDest.magnitude <= owner.unstickGoalDistance || destMoved.magnitude > 5f)
        {
            unstickAnchor = here;
            unstickSince = now;
            progressDestination = dest;
            wideAnchor = here;
            bestDestDistance = toDest.magnitude;
            progressSince = now;
            return;
        }
        Vector3 off = here - unstickAnchor; off.y = 0f;
        if (off.magnitude > owner.unstickRadius) { unstickAnchor = here; unstickSince = now; }
        // No progress counts only while it also stays within twice the radius (jumping about on one patch): a long
        // way round on a winding path does not get closer in a straight line either (264 false unsticks on patrol).
        Vector3 offWide = here - wideAnchor; offWide.y = 0f;
        if (offWide.magnitude > owner.unstickRadius * 2f) { wideAnchor = here; bestDestDistance = toDest.magnitude; progressSince = now; }
        if (toDest.magnitude < bestDestDistance - 3f) { bestDestDistance = toDest.magnitude; progressSince = now; }
        bool still = now - unstickSince >= owner.unstickTime;
        bool noProgress = now - progressSince >= owner.unstickTime;
        if (!still && !noProgress) return;
        unstickSince = now;
        progressSince = now;
        bestDestDistance = toDest.magnitude;

        // Again soon after the last time: it was put back on the bad patch; farther, and around it rather than along.
        bool again = now - lastUnstickAt < 20f;
        unstickRepeats = again ? unstickRepeats + 1 : 0;
        lastUnstickAt = now;
        if (!FindUnstickPoint(here, dest, unstickRepeats, out Vector3 to)) return;
        float stuckFor = owner.unstickTime;
        agent.Warp(to);
        SetPathNow(dest);
        unstickAnchor = to;
        RunLog.Event("stalker.unstick").Str("move", move).Str("why", still ? "still" : "no_progress").Num("repeat", unstickRepeats)
            .Vec("from", here).Vec("to", to).Vec("destination", dest).Num("stuck_for", stuckFor).Send();
    }

    bool FindUnstickPoint(Vector3 here, Vector3 dest, int repeats, out Vector3 point)
    {
        point = here;
        var filter = StalkerNavFilter;
        var candidates = new List<Vector3>();
        float reach = owner.unstickDistance * (1f + repeats);
        // Along its path first, past the bad patch (not when that already failed).
        if (repeats == 0 && NavMesh.CalculatePath(OnStalkerMesh(here), dest, filter, unstickPath) && unstickPath.corners.Length > 1)
        {
            var c = unstickPath.corners;
            float walked = 0f;
            foreach (float want in new[] { owner.unstickDistance * 1.5f, owner.unstickDistance })
            {
                walked = 0f;
                for (int i = 1; i < c.Length; i++)
                {
                    float seg = Vector3.Distance(c[i - 1], c[i]);
                    if (walked + seg >= want) { candidates.Add(Vector3.Lerp(c[i - 1], c[i], (want - walked) / Mathf.Max(seg, 0.01f))); break; }
                    walked += seg;
                }
            }
        }
        // Else around it.
        for (int k = 0; k < 8; k++)
            candidates.Add(here + Quaternion.AngleAxis(k * 45f, Vector3.up) * Vector3.forward * reach);

        Transform player = perception.Player;
        bool found = false;
        foreach (bool needHidden in new[] { true, false })
        {
            foreach (var want in candidates)
            {
                if (!NavMesh.SamplePosition(want, out NavMeshHit hit, 3f, filter)) continue;
                Vector3 p = hit.position;
                Vector3 moved = p - here; moved.y = 0f;
                if (moved.magnitude < owner.unstickRadius * 0.5f) continue;
                if (!NavMesh.CalculatePath(p, dest, filter, unstickPath) || unstickPath.status != NavMeshPathStatus.PathComplete) continue;
                if (needHidden && player != null
                    && !Physics.Linecast(player.position + Vector3.up * 1.6f, p + Vector3.up * owner.EyeHeightWorld, owner.obstacleMask, QueryTriggerInteraction.Ignore))
                    continue;
                point = p;
                found = true;
                break;
            }
            if (found) break;
        }
        return found;
    }

    // ---------- Passive moves (D34) ----------

    // Walk to a point at a given speed (Follow, Withdraw). Returns true once there.
    public bool WalkTo(Vector3 point, float speed)
    {
        CalmSteering(speed);
        agent.isStopped = false;
        point = OnStalkerMesh(point);
        // (Not while a path is being worked out: with no path yet, it asked again every frame and never got one;
        // 2026-12-09, following a candle ping 118 m off it stood still for half a minute.)
        // (Compared with the point asked for: see RequestPath.)
        if (!agent.pathPending && (!hasRequested || (requestedDestination - point).sqrMagnitude > 0.25f || !agent.hasPath)) SetPathNow(point);
        if (agent.pathPending) return false;
        return !agent.hasPath || agent.remainingDistance <= Mathf.Max(owner.waypointTolerance, agent.stoppingDistance + 0.25f);
    }

    // Stand still and turn towards a point (Watch).
    public void HoldAndFace(Vector3 point)
    {
        agent.isStopped = true;
        agent.ResetPath(); hasRequested = false;
        agent.updateRotation = false;
        Vector3 d = point - owner.transform.position; d.y = 0f;
        if (d.sqrMagnitude > 0.01f)
            owner.transform.rotation = Quaternion.Slerp(owner.transform.rotation, Quaternion.LookRotation(d), 1f - Mathf.Exp(-6f * Time.deltaTime));
    }

    // Movement after watching: steering by the agent again.
    public void ReleaseHold()
    {
        agent.updateRotation = true;
        agent.isStopped = false;
    }

    // A deliberate noise, such as a branch snapping (Make noise). Heard by the player (sound) and by
    // anything listening to Stalker noises (the Player AI).
    public void MakeStalkNoise()
    {
        NoiseSystem.Emit(owner.transform.position, owner.stalkNoiseRadius, NoiseSource.Stalker, "stalker_snap");
        if (owner.audioSource == null) return;
        float volume = ListenerOcclusionVolume(owner.audioSource);
        if (owner.stalkNoiseClip != null)
        {
            owner.audioSource.pitch = 1f;
            owner.audioSource.PlayOneShot(owner.stalkNoiseClip, volume);
        }
        else if (owner.footstepSounds != null && owner.footstepSounds.Length > 0)
        {
            owner.audioSource.pitch = 0.6f;
            owner.audioSource.PlayOneShot(owner.footstepSounds[0], volume);
        }
    }

    // Sound only (what the human hears): like the noise rule (D22), terrain or cover between the Stalker and the
    // audio listener muffles its footsteps, noises and scream. Sets a low-pass filter on the source's object
    // (shared by every source there) and returns the volume multiplier. No gameplay effect.
    float ListenerOcclusionVolume(AudioSource source)
    {
        if (listener == null || !listener.isActiveAndEnabled) listener = Object.FindAnyObjectByType<AudioListener>();
        bool occluded = listener != null
            && NoiseSystem.IsOccluded(owner.transform.position, listener.transform.position, owner.obstacleMask);

        if (!source.TryGetComponent(out AudioLowPassFilter lowPass))
            lowPass = source.gameObject.AddComponent<AudioLowPassFilter>();
        lowPass.cutoffFrequency = occluded ? owner.occludedSoundCutoff : 22000f;
        return occluded ? owner.occludedSoundVolume : 1f;
    }

    public NavMeshQueryFilter NavFilter => StalkerNavFilter;
    public NavMeshPath ScratchPath => searchPath;

    readonly NavMeshPath searchPath = new NavMeshPath();
    NavMeshQueryFilter StalkerNavFilter => new NavMeshQueryFilter { agentTypeID = agent != null ? agent.agentTypeID : 0, areaMask = NavMesh.AllAreas };

    // Where the Stalker stands to check a hiding spot: its searchPoint, or the nearest point on the
    // Stalker's NavMesh to the spot's centre. Cached per spot.
    readonly System.Collections.Generic.Dictionary<HidingSpot, Vector3> searchPoints = new System.Collections.Generic.Dictionary<HidingSpot, Vector3>();
    public Vector3 SearchPointFor(HidingSpot spot)
    {
        if (searchPoints.TryGetValue(spot, out Vector3 cached)) return cached;
        Vector3 wanted = spot.searchPoint != null ? spot.searchPoint.position : spot.Footprint.center;
        Vector3 result = wanted;
        var filter = StalkerNavFilter;
        float range = Mathf.Max(spot.Footprint.extents.x, spot.Footprint.extents.z) + 4f;
        if (NavMesh.SamplePosition(wanted, out NavMeshHit hit, range, filter)) result = hit.position;
        searchPoints[spot] = result;
        return result;
    }

    public void ClearPath() { agent.ResetPath(); hasRequested = false; }

    // ---------- Patrol by area (stage 4g, D27) ----------
    // The brain chooses an area (a zone); these actions walk it: the area's patrol points in random order
    // (at most maxPointsPerZoneVisit), or random reachable spots in a zone without points. Nothing here
    // uses the player's position.

    public IReadOnlyList<PatrolArea> PatrolAreas
    {
        get
        {
            if (patrolAreas == null) patrolAreas = StalkerPatrol.BuildAreas(owner.patrolPoints, ZoneRegistry.All);
            return patrolAreas;
        }
    }

    public PatrolArea CurrentPatrolArea { get; private set; }

    // True when there is no visit or the current one has no stops left.
    public bool PatrolVisitDone => CurrentPatrolArea == null || patrolQueue.Count == 0;

    public void BeginPatrolVisit(PatrolArea area)
    {
        CurrentPatrolArea = area;
        patrolQueue.Clear();
        patrolLegIssued = false;
        if (area == null) return;

        var points = new List<Transform>();
        foreach (var p in area.Points) if (p != null) points.Add(p);
        for (int i = 0; i < points.Count - 1; i++)
        {
            int j = Random.Range(i, points.Count);
            (points[i], points[j]) = (points[j], points[i]);
        }
        int n = Mathf.Min(points.Count, Mathf.Max(1, owner.maxPointsPerZoneVisit));
        for (int i = 0; i < n; i++) patrolQueue.Add(points[i].position);

        if (points.Count == 0 && area.Zone != null)
            for (int k = 0; k < Mathf.Max(1, owner.randomSpotsPerZone); k++)
                if (TryRandomSpotIn(area.Zone, out Vector3 spot)) patrolQueue.Add(spot);
    }

    // Walks the current visit at patrol speed. Returns true on the frame the last stop is reached
    // (or skipped because it cannot be reached).
    public bool PatrolVisitStep()
    {
        CalmSteering(owner.patrolSpeed);
        bool resumed = Time.frameCount - lastPatrolFrame > 1;   // something else moved the agent meanwhile
        lastPatrolFrame = Time.frameCount;
        if (patrolQueue.Count == 0) return false;

        if (!patrolLegIssued || resumed)
        {
            agent.isStopped = false;
            hasRequested = false; agent.SetDestination(patrolQueue[0]);
            patrolLegIssued = true;
            float dist = Vector3.Distance(owner.transform.position, patrolQueue[0]);
            patrolLegDeadline = EpisodeClock.Now + dist / Mathf.Max(0.5f, owner.patrolSpeed) * 2f + 10f;
            return false;
        }
        if (agent.pathPending) return false;

        float arrive = Mathf.Max(owner.waypointTolerance, agent.stoppingDistance + 0.25f);
        bool arrived = agent.hasPath && agent.remainingDistance <= arrive;
        bool unreachable = !agent.hasPath || agent.pathStatus == NavMeshPathStatus.PathInvalid;
        bool timedOut = EpisodeClock.Now > patrolLegDeadline;
        if (!arrived && !unreachable && !timedOut) return false;

        patrolQueue.RemoveAt(0);
        patrolLegIssued = false;
        return patrolQueue.Count == 0;
    }

    // A random point in the zone that is on the Stalker NavMesh, inside the zone and reachable.
    bool TryRandomSpotIn(Zone zone, out Vector3 spot)
    {
        spot = default;
        var filter = StalkerNavFilter;
        Vector2 size = zone.Size;
        Quaternion yaw = Quaternion.Euler(0f, zone.transform.eulerAngles.y, 0f);
        for (int i = 0; i < 15; i++)
        {
            Vector3 local = new Vector3((Random.value - 0.5f) * size.x, 0f, (Random.value - 0.5f) * size.y);
            Vector3 p = zone.transform.position + yaw * local;
            if (Physics.Raycast(new Vector3(p.x, p.y + 500f, p.z), Vector3.down, out RaycastHit ground, 1000f, ~0, QueryTriggerInteraction.Ignore))
                p = ground.point;
            if (!NavMesh.SamplePosition(p, out NavMeshHit hit, 4f, filter) || !zone.Contains(hit.position)) continue;
            if (!NavMesh.CalculatePath(agent.nextPosition, hit.position, filter, searchPath) || searchPath.status != NavMeshPathStatus.PathComplete) continue;
            spot = hit.position;
            return true;
        }
        return false;
    }

    public void ResetPatrolRoute()
    {
        CurrentPatrolArea = null;
        patrolQueue.Clear();
        patrolLegIssued = false;
    }

    public void WarpTo(Vector3 worldPosition)
    {
        if (agent != null)
        {
            agent.Warp(worldPosition);
            agent.ResetPath(); hasRequested = false;
            agent.isStopped = false;
        }
        else
        {
            owner.transform.position = worldPosition;
        }
    }

    public void ResumeMovement()
    {
        if (agent != null)
            agent.isStopped = false;
    }

    // ---------- Attack ----------

    public void StartAttack(Transform target) => owner.StartCoroutine(AttackRoutine(target));

    public void StopRoutines() => owner.StopAllCoroutines();

    // Aimed attack (D36): a short wind-up in which it stops and turns to face the player (attackTurnSpeed),
    // then a lunge along its facing. The hit lands if, at the end of the lunge, the player is within
    // attackReach and within attackHitAngle of its facing. Then a short recovery. Sidestepping at the last
    // moment with a fast sprint can still beat the turn; standing still or walking sideways cannot.
    IEnumerator AttackRoutine(Transform target)
    {
        if (target == null || state.IsStunned) yield break;

        state.IsAttacking = true;
        agent.isStopped = true;
        agent.ResetPath(); hasRequested = false;
        agent.updateRotation = false;

        RunLog.Event("stalker.attack_start")
            .Num("dist", Vector3.Distance(owner.transform.position, target.position))
            .Send();

        Animator animator = owner.animator;
        if (animator != null)
            animator.SetBool(owner.attackBoolName, true);

        // The first catch is a grab: already in reach and in front of it, it grabs at once (the capture
        // cutscene follows), with no wind-up while it is still braking.
        if (owner.instantFirstGrab && GameManager.Instance != null && !GameManager.Instance.hasBeenCaught && InHitZone(target))
        {
            if (owner.killOnAttack) TryKillTarget(target);
            RunLog.Event("stalker.attack_end").Bool("connected", true).Bool("grab", true).Send();
            EndAttack(animator);
            yield break;
        }

        // Wind-up: face the player.
        float t = 0f;
        while (t < owner.attackWindup)
        {
            if (target == null) { EndAttack(animator); yield break; }
            TurnTowards(target.position, owner.attackTurnSpeed);
            t += Time.deltaTime;
            yield return null;
        }

        // Lunge along the facing.
        t = 0f;
        float lungeSpeed = owner.attackLungeTime > 0f ? owner.attackLungeDistance / owner.attackLungeTime : 0f;
        while (t < owner.attackLungeTime)
        {
            if (target == null) { EndAttack(animator); yield break; }
            Vector3 toTarget = target.position - owner.transform.position; toTarget.y = 0f;
            // Do not lunge through the player: stop when already in contact.
            if (toTarget.magnitude > 1.2f)
                agent.Move(owner.transform.forward * lungeSpeed * Time.deltaTime);
            TurnTowards(target.position, owner.attackTurnSpeed * 0.5f);
            t += Time.deltaTime;
            yield return null;
        }

        // The hit.
        bool connected = false;
        float finalDist = 0f, finalAngle = 0f;
        if (target != null)
        {
            Vector3 d = target.position - owner.transform.position; d.y = 0f;
            finalDist = d.magnitude;
            finalAngle = Vector3.Angle(owner.transform.forward, d);
            connected = finalDist <= owner.attackReach && finalAngle <= owner.attackHitAngle * 0.5f;
            if (connected && owner.killOnAttack) TryKillTarget(target);
        }

        RunLog.Event("stalker.attack_end")
            .Bool("connected", connected)
            .Num("dist", finalDist)
            .Num("angle", finalAngle)
            .Send();

        // Recovery; after a hit it stays a little longer, so the player can get the flashlight on it.
        t = 0f;
        // The pause also delays the next swing, so afterwards it still backs off first (KeepDistance).
        float recovery = owner.attackRecovery + (connected ? owner.postHitPause : 0f);
        if (connected) state.LastAttackTime += owner.postHitPause;
        while (t < recovery)
        {
            t += Time.deltaTime;
            yield return null;
        }
        EndAttack(animator);
    }

    bool InHitZone(Transform target)
    {
        Vector3 d = target.position - owner.transform.position; d.y = 0f;
        return d.magnitude <= owner.attackReach && Vector3.Angle(owner.transform.forward, d) <= owner.attackHitAngle * 0.5f;
    }

    void EndAttack(Animator animator)
    {
        agent.updateRotation = true;
        agent.isStopped = false;
        if (animator != null)
            animator.SetBool(owner.attackBoolName, false);
        state.IsAttacking = false;
    }

    void TurnTowards(Vector3 point, float degreesPerSecond)
    {
        Vector3 d = point - owner.transform.position; d.y = 0f;
        if (d.sqrMagnitude < 0.0001f) return;
        owner.transform.rotation = Quaternion.RotateTowards(owner.transform.rotation, Quaternion.LookRotation(d), degreesPerSecond * Time.deltaTime);
    }

    void TryKillTarget(Transform target)
    {
        if (target == null) return;

        var gameState = GameManager.Instance.GetState();
        if (gameState == GameState.Caught ||
            gameState == GameState.Dragging ||
            gameState == GameState.GettingUp ||
            gameState == GameState.Escaped)
            return;

        var ph = target.GetComponent<PlayerHealth>()
              ?? target.GetComponentInChildren<PlayerHealth>()
              ?? target.root.GetComponent<PlayerHealth>();

        if (ph == null)
        {
            var playerGO = GameObject.FindGameObjectWithTag(owner.targetTag);
            if (playerGO != null)
                ph = playerGO.GetComponent<PlayerHealth>() ?? playerGO.GetComponentInChildren<PlayerHealth>();
        }

        if (ph == null) return;

        if (!GameManager.Instance.hasBeenCaught)
        {
            state.ReportCapture();
            CaptureSequence.Trigger(target, owner.transform);
            return;
        }

        RunLog.Event("stalker.hit").Vec("s_pos", owner.transform.position).Send();
        ph.TakeDamage(1);
    }

    // ---------- Presentation ----------

    // Active from the start (D34): the agent moves and the animator uses its "triggered" (awake) pose.
    // The old activation prompt is not shown any more.
    public void OnStartActive()
    {
        if (agent != null && agent.isOnNavMesh)
            agent.isStopped = false;

        Animator animator = owner.animator;
        if (animator != null && !string.IsNullOrEmpty(owner.triggeredBoolName))
            animator.SetBool(owner.triggeredBoolName, true);
    }

    public void Scream()
    {
        if (owner.scream != null)
        {
            if (screamBaseVolume < 0f) screamBaseVolume = owner.scream.volume;
            owner.scream.volume = screamBaseVolume * ListenerOcclusionVolume(owner.scream);
            owner.scream.Play();
        }
        NoiseSystem.Emit(owner.transform.position, owner.screamNoise, NoiseSource.Stalker, "stalker_scream");
    }

    public void OnStunned()
    {
        if (agent != null)
        {
            agent.updateRotation = true;   // a stun can interrupt a swing (D36), which turns it by hand
            agent.isStopped = true;
            agent.ResetPath(); hasRequested = false;
            agent.velocity = Vector3.zero;
        }

        Animator animator = owner.animator;
        if (animator != null)
        {
            animator.SetBool(owner.attackBoolName, false);
            animator.SetBool(owner.runParamName, false);
            animator.SetBool(owner.walkParamName, false);
            animator.SetTrigger("stunned");
        }
    }

    public void OnStunRecoveredAnimation()
    {
        Animator animator = owner.animator;
        if (animator != null)
        {
            animator.SetBool("isStunned", false);
            animator.SetBool(owner.runParamName, false);
            animator.SetBool(owner.walkParamName, true); // resume walking after stun
        }
    }

    public void SetPatrolAnimation()
    {
        Animator animator = owner.animator;
        if (animator != null)
        {
            animator.SetBool(owner.attackBoolName, false);
            animator.SetBool(owner.runParamName, false);
            animator.SetBool(owner.walkParamName, true); // back to walking on patrol
        }
    }

    public void UpdateAnimation()
    {
        Animator animator = owner.animator;
        if (animator == null) return;

        // Exorcised (stage 4f) uses the stun pose until it has its own animation.
        bool stunnedPose = state.IsStunned || state.IsExorcised;
        animator.SetBool("isStunned", stunnedPose);

        if (stunnedPose)
        {
            if (!string.IsNullOrEmpty(owner.walkParamName)) animator.SetBool(owner.walkParamName, false);
            if (!string.IsNullOrEmpty(owner.runParamName)) animator.SetBool(owner.runParamName, false);
            if (!string.IsNullOrEmpty(owner.attackBoolName)) animator.SetBool(owner.attackBoolName, false);
            return;
        }

        bool isMoving = agent.velocity.magnitude > 0.1f && !agent.isStopped;

        if (state.IsChasing)
        {
            // chasing — run, don't walk
            if (!string.IsNullOrEmpty(owner.walkParamName)) animator.SetBool(owner.walkParamName, false);
            if (!string.IsNullOrEmpty(owner.runParamName)) animator.SetBool(owner.runParamName, isMoving);
        }
        else
        {
            // patrolling / searching — walk, don't run
            if (!string.IsNullOrEmpty(owner.runParamName)) animator.SetBool(owner.runParamName, false);
            if (!string.IsNullOrEmpty(owner.walkParamName)) animator.SetBool(owner.walkParamName, isMoving);
        }
    }

    // Sneaking footsteps (stalking or creeping, 2026-11-27): heard only close to the listener, fading to silence
    // at sneakFootstepSilentDistance. Sound only; the noise events are unchanged. Call after ListenerOcclusionVolume,
    // which finds the listener.
    float SneakFootstepFade()
    {
        if (listener == null) return 1f;
        Vector3 d = listener.transform.position - owner.transform.position; d.y = 0f;
        float full = owner.sneakFootstepFullDistance, silent = Mathf.Max(owner.sneakFootstepSilentDistance, full + 0.01f);
        return 1f - Mathf.Clamp01((d.magnitude - full) / (silent - full));
    }

    float CreepRandom(float min, float max) => min + (float)creepRng.NextDouble() * Mathf.Max(0f, max - min);

    // An occasional branch snap or leaf rustle while creeping: a small noise, and a sound for the player.
    void UpdateCreepSounds()
    {
        if (!Creeping) { nextCreepSoundTime = -1f; return; }
        if (nextCreepSoundTime < 0f) { nextCreepSoundTime = EpisodeClock.Now + CreepRandom(owner.creepSoundIntervalMin, owner.creepSoundIntervalMax); return; }
        if (EpisodeClock.Now < nextCreepSoundTime) return;
        nextCreepSoundTime = EpisodeClock.Now + CreepRandom(owner.creepSoundIntervalMin, owner.creepSoundIntervalMax);

        NoiseSystem.Emit(owner.transform.position, owner.creepSoundNoise, NoiseSource.Stalker, "stalker_creep_snap");
        if (owner.audioSource == null) return;
        bool hasClips = owner.creepSounds != null && owner.creepSounds.Length > 0;
        AudioClip clip = hasClips ? owner.creepSounds[creepRng.Next(owner.creepSounds.Length)]
                       : (owner.footstepSounds != null && owner.footstepSounds.Length > 0 ? owner.footstepSounds[0] : null);
        if (clip == null) return;
        owner.audioSource.pitch = hasClips ? CreepRandom(0.9f, 1.1f) : 0.6f;
        owner.audioSource.PlayOneShot(clip, owner.creepSoundVolume * ListenerOcclusionVolume(owner.audioSource));
    }

    public void UpdateFootsteps()
    {
        UpdateCreepSounds();

        bool isMoving = agent.velocity.magnitude > 0.1f && agent.remainingDistance > agent.stoppingDistance;

        if (!isMoving)
        {
            stepTimer = 0f;
            return;
        }

        float currentStepInterval = owner.stepInterval;
        if (state.IsChasing)
            currentStepInterval *= 0.7f;
        bool stalking = state.IsStalking && !state.IsChasing;

        stepTimer += Time.deltaTime;

        if (stepTimer >= currentStepInterval)
        {
            bool creeping = Creeping && stalking;
            NoiseSystem.Emit(owner.transform.position,
                state.IsChasing ? owner.chaseFootstepNoise : creeping ? owner.creepFootstepNoise : stalking ? owner.stalkFootstepNoise : owner.footstepNoise,
                NoiseSource.Stalker, state.IsChasing ? "stalker_footstep_run" : creeping ? "stalker_footstep_creep" : stalking ? "stalker_footstep_stalk" : "stalker_footstep");

            if (owner.footstepSounds.Length > 0 && owner.audioSource != null)
            {
                AudioClip clip = owner.footstepSounds[Random.Range(0, owner.footstepSounds.Length)];
                float volume = owner.footstepVolume * (creeping ? owner.creepFootstepVolume : stalking ? owner.stalkFootstepVolume : 1f) * ListenerOcclusionVolume(owner.audioSource);
                if (stalking) volume *= SneakFootstepFade();
                owner.audioSource.pitch = state.IsChasing ? 1.2f : 1.0f;
                owner.audioSource.PlayOneShot(clip, volume);
            }

            stepTimer = 0f;
        }
    }
}
