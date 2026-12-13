using UnityEngine;
using UnityEngine.AI;

// The player bot's driver (stage 6b, STAGE6_PLAN.md 3.5): turns "go there, look at that, use it" into a
// PlayerInputFrame, the only way the bot plays (D3, D19). It knows its own body (position, view direction,
// stamina) and the walkable NavMesh, like a person who knows the map; nothing about the Stalker.
//
// Path following on the Humanoid NavMesh with repathing; a turn-rate-limited look (yaw and pitch); the last few
// metres to an object walked straight at it (a candle may stand off the NavMesh); Interact pressed only while the
// on-screen prompt offers the wanted interaction; stuck recovery: sidestep and jump, a new path, and after
// repeated failures the goal is reported unreachable so the decision layer can choose another.
public class BotDriver
{
    // PROPOSED values.
    public float turnSpeed = 300f;          // degrees per second, yaw and pitch
    public float repathInterval = 1.5f;
    public float cornerReach = 1.2f;        // a path corner counts as passed within this horizontal distance
    public float straightApproach = 6f;     // within this of an object, walk straight at it
    public float stuckWindow = 2f;          // seconds to move at least stuckDistance
    public float stuckDistance = 0.8f;
    public float unstickTime = 0.8f;        // seconds of sidestep and jump
    public int failuresBeforeGiveUp = 4;
    public float noProgressTime = 12f;      // seconds without getting at least progressStep closer: unreachable
    public float progressStep = 1f;         // (owner, 2026-12-07: it jumped and sidestepped on one spot for 100 s)
    public float partialGiveUpDistance = 6f; // at the end of a partial path this far or more from the goal: unreachable
    public float sprintAbove = 0.6f;        // stamina fraction to start sprinting on long legs
    public float sprintBelow = 0.2f;        // and to stop
    public float sprintMinDistance = 40f;
    public float sprintAlwaysResume = 0.3f; // stamina fraction to sprint again when told to sprint all the way
    public float scanAngle = 45f;           // looking around while exploring: degrees either side of the way
    public float scanPeriod = 5f;           // seconds for one look left and right
    public float walkPitch = -6f;           // degrees: walking, it looks a little below the horizon, not at its feet

    static readonly NavMeshQueryFilter Humanoid = new NavMeshQueryFilter { agentTypeID = 0, areaMask = NavMesh.AllAreas };

    readonly PlayerMovement body;
    readonly Transform view;
    readonly NavMeshPath path = new NavMeshPath();

    // The current goal.
    Vector3 goal;
    bool hasGoal;
    float arriveDistance;
    Vector3 pathGoal;   // the goal on the NavMesh
    int corner;
    float nextRepath;

    // Progress and recovery.
    Vector3 progressFrom;
    float progressCheckAt;
    float unstickUntil;
    int unstickSide = 1;
    public int Failures { get; private set; }
    public bool Unreachable => Failures >= failuresBeforeGiveUp || noProgress;
    float bestDistance;
    float bestAt;
    bool noProgress;

    bool sprinting;
    bool interactHeld;   // Interact is a press: release it for a frame between presses

    public bool Arrived { get; private set; }
    public Vector3[] PathCorners => hasGoal ? path.corners : System.Array.Empty<Vector3>();   // debug view
    public float DistanceToGoal { get; private set; }

    public BotDriver(PlayerMovement body, Transform view)
    {
        this.body = body;
        this.view = view;
    }

    // Go to `point`; arrived within `arrive` metres (horizontal). A new goal resets recovery.
    public void SetGoal(Vector3 point, float arrive, float now)
    {
        Vector3 d = point - goal;
        d.y = 0f;
        if (hasGoal && d.magnitude < 0.5f) { arriveDistance = arrive; return; }
        goal = point;
        hasGoal = true;
        arriveDistance = arrive;
        pathGoal = NavMesh.SamplePosition(point, out NavMeshHit hit, 8f, Humanoid) ? hit.position : point;
        nextRepath = now;
        Failures = 0;
        progressFrom = body.transform.position;
        progressCheckAt = now + stuckWindow;
        Arrived = false;
        bestDistance = float.MaxValue;
        bestAt = now;
        noProgress = false;
    }

    public void ClearGoal()
    {
        hasGoal = false;
        Arrived = false;
        path.ClearCorners();
    }

    public void Reset()
    {
        ClearGoal();
        Failures = 0;
        noProgress = false;
        unstickUntil = 0f;
        sprinting = false;
        interactHeld = false;
    }

    // One frame of input. `lookAt`: where to point the view (null: along the path, looking around if `scan`).
    // `interact`: press Interact when the prompt shows this interaction kind (null: never). `prompt`: the kind on
    // screen now ("" for none).
    // `sprintAlways`: sprint whatever the distance while stamina lasts (fleeing). `crouch`: hold Crouch.
    public PlayerInputFrame Drive(float now, float dt, Vector3? lookAt, bool scan, string interact, string prompt, bool allowSprint,
                                  bool sprintAlways = false, bool crouch = false)
    {
        var frame = new PlayerInputFrame();
        Vector3 position = body.transform.position;

        Vector3 moveTarget = position;
        bool moving = false;
        if (hasGoal)
        {
            Vector3 toGoal = goal - position;
            toGoal.y = 0f;
            DistanceToGoal = toGoal.magnitude;
            Arrived = DistanceToGoal <= arriveDistance;
            if (!Arrived)
            {
                moving = true;
                if (now >= nextRepath) Repath(position, now);
                moveTarget = DistanceToGoal <= straightApproach ? goal : NextCorner(position);
                // At the end of a partial path with the goal still far: the walkable way ends here (the back of the
                // Stalker's cave, with the goal on the ground above it). Unreachable at once, instead of walking into
                // the wall until the stuck checks give up (owner's replay 2026-12-09: 11 s still at the cave's end).
                if (path.status == NavMeshPathStatus.PathPartial && corner >= path.corners.Length
                    && DistanceToGoal > partialGiveUpDistance) noProgress = true;
                CheckProgress(position, now);
                // Moving but never getting closer (circling, or sidestepping on one spot): give up on it.
                if (DistanceToGoal < bestDistance - progressStep) { bestDistance = DistanceToGoal; bestAt = now; }
                else if (now - bestAt > noProgressTime) noProgress = true;
            }
            else bestAt = now;
        }

        // Look: at the object, else along the way (a little below the horizon), swinging left and right to look
        // around while exploring; standing, straight ahead.
        Vector3 eye = body.SightEyePoint;
        Vector3 lookPoint;
        if (lookAt.HasValue) lookPoint = lookAt.Value;
        else
        {
            Vector3 way = moving ? Flat(moveTarget - position) : Flat(view.forward);
            if (scan) way = Quaternion.AngleAxis(scanAngle * Mathf.Sin(now * 2f * Mathf.PI / scanPeriod), Vector3.up) * way;
            lookPoint = eye + way * 10f + Vector3.up * (10f * Mathf.Tan(walkPitch * Mathf.Deg2Rad));
        }
        frame.Look = LookStep(eye, view.forward, lookPoint, turnSpeed * dt);

        if (moving)
        {
            Vector3 to = moveTarget - position;
            to.y = 0f;
            // Walk in the direction of the target relative to where the body faces (strafing is allowed, as a
            // person walks sideways while looking at something).
            Vector3 facing = Flat(view.forward);
            Vector3 right = new Vector3(facing.z, 0f, -facing.x);
            Vector3 dir = to.sqrMagnitude > 0.0001f ? to.normalized : Vector3.zero;
            frame.Move = new Vector2(Vector3.Dot(dir, right), Vector3.Dot(dir, facing));
            if (frame.Move.sqrMagnitude > 0.0001f) frame.Move = frame.Move.normalized;

            if (now < unstickUntil)
            {
                frame.Move = new Vector2(unstickSide, -0.3f).normalized;
                frame.Jump = true;
            }

            float stamina = body.maxStamina > 0f ? body.currentStamina / body.maxStamina : 0f;
            // Out of stamina it walks until sprintAlwaysResume is back, rather than sprinting each sliver it
            // regains (owner's replay 2026-12-09: it toggled sprint every frame at 1% stamina and never recovered).
            if (sprintAlways && allowSprint) sprinting = sprinting ? stamina > 0.02f : stamina > sprintAlwaysResume;
            else if (!allowSprint || DistanceToGoal < sprintMinDistance * 0.5f || stamina < sprintBelow) sprinting = false;
            else if (stamina > sprintAbove && DistanceToGoal > sprintMinDistance) sprinting = true;
            frame.Sprint = sprinting && frame.Move.y > 0.5f;
        }
        else sprinting = false;

        frame.Crouch = crouch && !frame.Sprint;

        // Use it when the prompt shows what we want.
        if (!string.IsNullOrEmpty(interact) && prompt == interact && !interactHeld)
        {
            frame.InteractPressed = true;
            interactHeld = true;
        }
        else interactHeld = false;
        return frame;
    }

    // Degrees to turn this frame towards `point`, at most `maxStep` on each axis. x = yaw right, y = pitch up.
    public static Vector2 LookStep(Vector3 eye, Vector3 forward, Vector3 point, float maxStep)
    {
        Vector3 to = point - eye;
        if (to.sqrMagnitude < 0.0001f) return Vector2.zero;
        Vector3 flatForward = Flat(forward), flatTo = Flat(to);
        float yaw = flatTo.sqrMagnitude > 0f ? Vector3.SignedAngle(flatForward, flatTo, Vector3.up) : 0f;
        float pitchNow = Mathf.Asin(Mathf.Clamp(forward.normalized.y, -1f, 1f)) * Mathf.Rad2Deg;
        float pitchWanted = Mathf.Asin(Mathf.Clamp(to.normalized.y, -1f, 1f)) * Mathf.Rad2Deg;
        return new Vector2(Mathf.Clamp(yaw, -maxStep, maxStep), Mathf.Clamp(pitchWanted - pitchNow, -maxStep, maxStep));
    }

    static Vector3 Flat(Vector3 v)
    {
        v.y = 0f;
        return v.sqrMagnitude > 0.0001f ? v.normalized : Vector3.forward;
    }

    void Repath(Vector3 position, float now)
    {
        nextRepath = now + repathInterval;
        corner = 0;
        // Off the walkable mesh (up a slope, 2026-12-07: it ran straight at its flee point up a hill it could not
        // climb, slid back towards the Stalker and tried again): the path starts at the nearest walkable point within
        // 12 m, which it walks to first (the path's first corner).
        bool onMesh = NavMesh.SamplePosition(position, out NavMeshHit from, 3f, Humanoid)
                      || NavMesh.SamplePosition(position, out from, 12f, Humanoid);
        if (!onMesh || !NavMesh.CalculatePath(from.position, pathGoal, Humanoid, path) || path.status == NavMeshPathStatus.PathInvalid)
            path.ClearCorners();
    }

    Vector3 NextCorner(Vector3 position)
    {
        var corners = path.corners;
        while (corner < corners.Length)
        {
            Vector3 d = corners[corner] - position;
            d.y = 0f;
            if (d.magnitude > cornerReach) return corners[corner];
            corner++;
        }
        return goal;
    }

    void CheckProgress(Vector3 position, float now)
    {
        if (now < progressCheckAt) return;
        Vector3 moved = position - progressFrom;
        moved.y = 0f;
        if (moved.magnitude < stuckDistance)
        {
            Failures++;
            unstickUntil = now + unstickTime;
            unstickSide = -unstickSide;
            nextRepath = now + unstickTime;   // a new path once free
        }
        else Failures = 0;   // only failures in a row count
        progressFrom = position;
        progressCheckAt = now + stuckWindow;
    }
}
