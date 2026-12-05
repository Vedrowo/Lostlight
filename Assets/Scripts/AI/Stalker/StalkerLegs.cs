using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations.Rigging;
using UnityEngine.LowLevel;
using UnityEngine.PlayerLoop;

// Procedural legs for the Stalker (owner request 2026-12-04). Visual only: it moves the Chain IK targets,
// the model's body (the Animator's object, "Model") and optional twitching bones. It reads nothing but the
// Stalker's own movement and the ground, changes nothing the Stalker's senses, decisions or actions use
// (the Stalker's collider is on its root, not on the model), and uses its own random generator, never
// UnityEngine.Random, so the Stalker's choices and seeded training episodes are unaffected.
//
// How it walks: every foot is planted in the world and stays there while the body moves on. When the body
// has moved (or turned) too far from where a foot wants to rest, or the leg is stretched near its full
// length, that foot steps to a new ground point a bit ahead of the body, found with a ray against the ground
// layer. A foot is never put farther from its hip than the leg can reach: an out-of-reach target makes the
// Chain IK point the whole leg straight at it and the upper leg whip around.
// The legs are not paired: each leg has its own randomly varied step distance, start delay, speed and lift,
// and steps can hesitate in the air, stutter and overshoot. The body follows the feet's ground height and
// slope and dips when a foot lands.
//
// Timing: the NavMeshAgent moves the Stalker after Update and before the Animator and the rig run. The feet
// are placed in a player loop step inserted between the two (after PreLateUpdate.AIUpdate, before
// PreLateUpdate.DirectorUpdateAnimationBegin), so a planted foot stays exactly where it was put.
// Twitching bones are turned in LateUpdate, after the rig, on top of the animated pose.
[DisallowMultipleComponent]
public class StalkerLegs : MonoBehaviour, IEpisodeReset
{
    [Serializable]
    public class Leg
    {
        [Tooltip("The Chain IK constraint's Target for this leg.")]
        public Transform target;
        [Tooltip("Multiplies the step distance for this leg only. Uneven legs (for example 0.7 and 1.3) look wrong in a good way.")]
        public float stepScale = 1f;

        [NonSerialized] public Transform hip;             // the Chain IK constraint's Root
        [NonSerialized] public ChainIKConstraint constraint;
        [NonSerialized] public Transform[] bones;         // hip to tip
        [NonSerialized] public Vector3[] solved;          // last frame's solved joint positions, in the hip's parent space
        [NonSerialized] public Vector3[] work, pose;
        [NonSerialized] public Quaternion[] poseRotation;
        [NonSerialized] public Vector3 poseNormal, solvedNormal;
        [NonSerialized] public float[] lengths;
        [NonSerialized] public bool hasSolved;
        [NonSerialized] public float reach;               // the chain's full length at the start pose
        [NonSerialized] public float restHipDistance;     // hip to foot in the start pose
        [NonSerialized] public Vector3 restLocal;         // rest point in the Stalker's local space, on its ground plane (y = 0)
        [NonSerialized] public float restHeight;          // the target's height above the Stalker's pivot in the scene, metres at the start scale
        [NonSerialized] public Quaternion restRotation;   // relative to the Stalker
        [NonSerialized] public Vector3 foot;              // planted world position (no lift)
        [NonSerialized] public Vector3 footNormal;
        [NonSerialized] public Quaternion footRotation;
        [NonSerialized] public bool stepping;
        [NonSerialized] public Vector3 from, to, toNormal;
        [NonSerialized] public Quaternion rotFrom;
        [NonSerialized] public float progress, duration, lift, lead, overshoot;
        [NonSerialized] public Vector3 overshootDir;
        [NonSerialized] public Vector3 shown;             // where the target was put last (after the reach limits)
        [NonSerialized] public bool hasShown;
        [NonSerialized] public float hesitateAt, hesitateLeft;
        [NonSerialized] public float threshold, readyAt, idle;
    }

    [Serializable]
    public class BoneTwitch
    {
        [Tooltip("A bone to twitch: the head, the neck, the spine, a jaw. Leg bones work too, but pull the feet off their targets.")]
        public Transform bone;
        [Tooltip("Largest twitch on each axis, degrees.")]
        public float maxAngle = 20f;
        [Tooltip("How often a twitch starts, per second.")]
        public float chancePerSecond = 0.4f;
        [Tooltip("How long a twitch is held, seconds (random between the two).")]
        public Vector2 holdTime = new Vector2(0.05f, 0.5f);
        [Tooltip("On: jumps into and out of the twitch instantly (uncanny). Off: eases.")]
        public bool snap = true;
        [Tooltip("A slow, constant wandering twist on top, degrees (0 = off).")]
        public float drift = 0f;
        [Tooltip("How fast the drift wanders.")]
        public float driftSpeed = 0.3f;

        [NonSerialized] public Quaternion goal, shown, baseRotation, written;
        [NonSerialized] public bool hasWritten, twitching;
        [NonSerialized] public float left, noiseSeed;
    }

    [Header("Parts (right-click the component > Find Legs And Body fills these)")]
    [Tooltip("Moved and tilted with the feet. The object with the Animator (\"Model\"). Optional.")]
    public Transform body;
    public Leg[] legs = new Leg[0];

    [Header("Leg solver")]
    [Tooltip("On: this script bends the legs itself, starting from last frame's leg shape and pulled towards the bend in your pose, so a leg cannot flip from one shape to another between frames. The Chain IK constraints are switched to weight 0 while it runs (and back when this component is switched off). Off: the Chain IK constraints bend the legs.")]
    public bool useOwnSolver = true;
    [Tooltip("How strongly the legs keep the bend of the animated pose (0 = only last frame's shape, 1 = always start from the pose like Chain IK).")]
    [Range(0f, 1f)] public float poseAttraction = 0.05f;
    [Tooltip("How strongly each joint keeps bending to the same side as in the pose (like a knee hint, for every joint). 1 = always; lower lets legs fold more freely, but nearly straight or tightly folded legs can then bend through to the other side.")]
    [Range(0f, 1f)] public float bendHint = 1f;
    [Tooltip("Solver passes per frame.")]
    [Range(1, 30)] public int solverIterations = 12;

    [Header("Ground")]
    [Tooltip("What the feet stand on. WhatIsGround by default; add rocks or other surfaces if they are on other layers.")]
    public LayerMask groundMask;
    [Tooltip("On: feet are put on the ground (plus Foot Clearance). Off: feet keep the height their targets had in the scene, above the Stalker's pivot.")]
    public bool feetOnGround = true;
    [Tooltip("How far above the ground a planted foot's target sits, metres (the thickness of the foot tip).")]
    public float footClearance = 0.05f;
    [Tooltip("The ground ray starts this far above a foot's rest point, metres.")]
    public float rayHeight = 6f;
    [Tooltip("And reaches this far below it, metres.")]
    public float rayDepth = 8f;

    [Header("Stepping (metres and seconds, at the Stalker's start scale)")]
    [Tooltip("How far the body may move away from a planted foot before the foot steps.")]
    public float stepDistance = 2.5f;
    [Tooltip("Step distance multiplier at running speed (longer strides).")]
    public float runStrideScale = 1.6f;
    [Tooltip("How far ahead of the rest point a foot lands, as a fraction of the step distance (when moving).")]
    [Range(0f, 1f)] public float stepLead = 0.5f;
    [Tooltip("Step time when walking slowly.")]
    public float stepTimeWalk = 0.45f;
    [Tooltip("Step time at running speed.")]
    public float stepTimeRun = 0.22f;
    [Tooltip("The speed counted as running (the chase speed).")]
    public float runSpeed = 17f;
    [Tooltip("How high a foot lifts.")]
    public float liftHeight = 0.7f;
    [Tooltip("Lift multiplier at running speed.")]
    public float runLiftScale = 1.4f;
    [Tooltip("The foot's height over a step (0 to 1 across, 0 to 1 up).")]
    public AnimationCurve liftCurve = new AnimationCurve(new Keyframe(0f, 0f, 0f, 4f), new Keyframe(0.35f, 1f), new Keyframe(1f, 0f, -1.5f, 0f));
    [Tooltip("How far along the step the foot is over time (0 to 1 across, 0 to 1 up).")]
    public AnimationCurve stepCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
    [Tooltip("Most legs in the air at once. Legs that are stretched too far step anyway.")]
    [Range(1, 4)] public int maxAirborne = 2;
    [Tooltip("A leg stretched more than this many step distances steps at once, whatever the limits.")]
    public float forceStepFactor = 2f;
    [Tooltip("How far a foot may be from its hip, as a fraction of the leg's full length. A foot beyond it steps at once, and no foot is ever put beyond it (an out-of-reach target makes the leg snap straight and whip around).")]
    [Range(0.5f, 1f)] public float maxStretch = 0.85f;
    [Tooltip("How close a foot may come to its hip, as a fraction of the leg's full length. Closer than this, the Chain IK has no clear way to bend the leg and flips the upper leg from side to side; feet are pushed outward to stay beyond it.")]
    [Range(0f, 0.8f)] public float minStretch = 0.35f;
    [Tooltip("While lifted, the foot also swings outward from the body by this fraction of the lift (a spider-like arc instead of straight up towards the hip).")]
    [Range(0f, 2f)] public float outwardSwing = 0.8f;
    [Tooltip("Standing still this long, a foot that is a bit off settles into place, seconds.")]
    public float settleTime = 1.2f;
    [Tooltip("When the Stalker moves farther than this in one frame (a teleport, a reset), the feet snap to the ground.")]
    public float teleportDistance = 6f;

    [Header("Uncanny")]
    [Tooltip("Each step's trigger distance varies by up to this fraction (0 = every step the same).")]
    [Range(0f, 1f)] public float distanceJitter = 0.4f;
    [Tooltip("Each step's time varies by up to this fraction.")]
    [Range(0f, 1f)] public float timeJitter = 0.4f;
    [Tooltip("Each step's lift varies by up to this fraction.")]
    [Range(0f, 1f)] public float liftJitter = 0.5f;
    [Tooltip("A leg that should step waits a random time up to this, seconds: steps come out of rhythm.")]
    public float stepDelayMax = 0.2f;
    [Tooltip("Chance that a step freezes in the air for a moment.")]
    [Range(0f, 1f)] public float hesitationChance = 0.2f;
    [Tooltip("How long a frozen step hangs, seconds (random between the two).")]
    public Vector2 hesitationTime = new Vector2(0.1f, 0.4f);
    [Tooltip("Stop-motion steps: the step moves in this many jumps (0 = smooth).")]
    [Range(0, 12)] public int stutterSteps = 0;
    [Tooltip("A foot can land up to this far past its spot and pull back, metres.")]
    public float overshootDistance = 0.4f;

    [Header("Body")]
    [Tooltip("On: the body is lowered by how far the targets were above the Stalker's pivot in the scene, so the pose stands with its feet on the ground (with Feet On Ground).")]
    public bool lowerBodyToFeet = true;
    [Tooltip("Extra body height, metres (negative = lower, positive = taller). Tune this in Play mode.")]
    public float bodyHeightOffset = 0f;
    [Tooltip("How much the body follows the ground height under its feet (0 to 1).")]
    [Range(0f, 1f)] public float bodyFollowHeight = 1f;
    [Tooltip("How much the body tilts to the slope under its feet (0 to 1).")]
    [Range(0f, 1f)] public float bodyTilt = 0.6f;
    [Tooltip("Largest body height change, metres.")]
    public float maxBodyOffset = 2f;
    [Tooltip("How quickly the body follows the feet.")]
    public float bodySmoothing = 3f;
    [Tooltip("How far the body sinks when a foot lands, metres (eased in and out, not a jolt). 0 = off.")]
    public float landDip = 0f;
    [Tooltip("How quickly the body recovers from a dip.")]
    public float dipRecovery = 4f;

    [Header("Twitching bones (after the rig, on top of the animation)")]
    public BoneTwitch[] twitches = new BoneTwitch[0];

    [Header("Random")]
    [Tooltip("Seed for this script's own random generator (the same seed gives the same weirdness).")]
    public int randomSeed = 1;

    System.Random rng;
    bool ready;
    float startScale = 1f;
    Vector3 lastPosition, velocity;
    float clock;
    bool restMeasured;
    Vector3 bodyBasePosition;
    Quaternion bodyBaseRotation;
    float bodyHeight, dip, dipTarget;
    Quaternion bodyTiltShown = Quaternion.identity;
    readonly List<Leg> candidates = new List<Leg>();

    float Scale => Mathf.Max(0.0001f, Mathf.Abs(transform.lossyScale.y) / startScale);

    // ---------- Setup ----------

    void Reset()
    {
        groundMask = LayerMask.GetMask("WhatIsGround");
        FindLegsAndBody();
    }

    [ContextMenu("Find Legs And Body")]
    void FindLegsAndBody()
    {
#if UNITY_EDITOR
        UnityEditor.Undo.RecordObject(this, "Find Legs And Body");
#endif
        var move = GetComponent<StalkerMove>();
        if (move != null && move.animator != null && move.animator.transform != transform) body = move.animator.transform;
        var found = new List<Leg>();
        foreach (var chain in GetComponentsInChildren<ChainIKConstraint>(true))
            if (chain.data.target != null) found.Add(new Leg { target = chain.data.target });
        legs = found.ToArray();
#if UNITY_EDITOR
        UnityEditor.EditorUtility.SetDirty(this);
#endif
    }

    void OnEnable()
    {
        if (!Application.isPlaying) return;
        if (!active.Contains(this)) active.Add(this);
        EnsureLoopStep();
        if (ready)
        {
            SnapFeet();
            SetConstraintWeights(0f);
        }
    }

    void OnDisable()
    {
        active.Remove(this);
        SetConstraintWeights(1f);
    }

    // The Chain IK constraints give way to the own solver while this component runs.
    void SetConstraintWeights(float weight)
    {
        if (!useOwnSolver || legs == null) return;
        foreach (var leg in legs)
            if (leg.constraint != null) leg.constraint.weight = weight;
    }

    void Start()
    {
        startScale = Mathf.Max(0.0001f, Mathf.Abs(transform.lossyScale.y));
        var chains = GetComponentsInChildren<ChainIKConstraint>(true);
        Quaternion inverse = Quaternion.Inverse(transform.rotation);
        foreach (var leg in legs)
        {
            if (leg.target == null) continue;
            Vector3 local = transform.InverseTransformPoint(leg.target.position);
            leg.restHeight = local.y * startScale;
            local.y = 0f;
            leg.restLocal = local;
            leg.restRotation = inverse * leg.target.rotation;
            FindChain(leg, chains);
        }
        if (body != null)
        {
            bodyBasePosition = body.localPosition;
            bodyBaseRotation = body.localRotation;
        }
        Restart();
        SetConstraintWeights(0f);
        ready = true;
    }

    // The leg's hip and full length, from the Chain IK constraint that uses its target.
    void FindChain(Leg leg, ChainIKConstraint[] chains)
    {
        leg.hip = null;
        leg.constraint = null;
        leg.bones = null;
        leg.reach = leg.restHipDistance = 0f;
        foreach (var chain in chains)
        {
            if (chain.data.target != leg.target || chain.data.root == null || chain.data.tip == null) continue;
            float length = 0f;
            for (Transform t = chain.data.tip; t != null && t != chain.data.root; t = t.parent)
                if (t.parent != null) length += Vector3.Distance(t.position, t.parent.position);
            // World lengths at the start scale (Scale is 1 then). Bone lengths do not depend on the pose; the
            // foot's rest distance from the hip does, so it is measured after the first animated frame (LateUpdate).
            var chainBones = new List<Transform>();
            for (Transform t = chain.data.tip; t != null; t = t.parent)
            {
                chainBones.Insert(0, t);
                if (t == chain.data.root) break;
            }
            leg.constraint = chain;
            leg.bones = chainBones.ToArray();
            leg.solved = new Vector3[leg.bones.Length];
            leg.work = new Vector3[leg.bones.Length];
            leg.pose = new Vector3[leg.bones.Length];
            leg.poseRotation = new Quaternion[leg.bones.Length];
            leg.poseNormal = leg.solvedNormal = Vector3.zero;
            leg.lengths = new float[leg.bones.Length];
            leg.hasSolved = false;
            leg.hip = chain.data.root;
            leg.reach = length;
            leg.restHipDistance = length;
            restMeasured = false;
            return;
        }
        Debug.LogWarning($"StalkerLegs: no Chain IK constraint uses {leg.target.name} as its target; that leg is not kept within reach.", this);
    }

    // Everything back to standing at rest, feet on the ground under the rest points.
    void Restart()
    {
        rng = new System.Random(randomSeed);
        clock = 0f;
        velocity = Vector3.zero;
        lastPosition = transform.position;
        bodyHeight = dip = dipTarget = 0f;
        bodyTiltShown = Quaternion.identity;
        if (body != null)
        {
            body.localPosition = bodyBasePosition;
            body.localRotation = bodyBaseRotation;
        }
        SnapFeet();
        foreach (var t in twitches)
        {
            if (t == null) continue;
            t.goal = t.shown = Quaternion.identity;
            t.hasWritten = t.twitching = false;
            t.left = 0f;
            t.noiseSeed = (float)rng.NextDouble() * 100f;
        }
    }

    void SnapFeet()
    {
        foreach (var leg in legs)
        {
            if (leg.target == null) continue;
            GroundFoot(leg, transform.TransformPoint(leg.restLocal), out leg.foot, out leg.footNormal);
            leg.footRotation = transform.rotation * leg.restRotation;
            leg.stepping = false;
            leg.readyAt = -1f;
            leg.idle = 0f;
            leg.threshold = NewThreshold(leg);
            leg.hasSolved = false;
            leg.hasShown = false;
        }
        lastPosition = transform.position;
    }

    // ---------- Each frame, after the NavMeshAgent moved the Stalker, before the rig ----------

    void Tick(float dt)
    {
        if (!ready) return;
        Vector3 position = transform.position;
        Vector3 delta = position - lastPosition;
        lastPosition = position;
        if (delta.magnitude > teleportDistance * Scale) SnapFeet();
        else if (dt > 0f) velocity = Vector3.Lerp(velocity, delta / dt, 1f - Mathf.Exp(-10f * dt));

        Vector3 up = transform.up;
        Vector3 flatVelocity = Vector3.ProjectOnPlane(velocity, up);
        float speed = flatVelocity.magnitude;
        float run = Mathf.Clamp01(speed / Mathf.Max(0.01f, runSpeed));
        clock += dt;

        UpdateSteps(dt, flatVelocity);
        StartSteps(dt, up, flatVelocity, speed, run);
        UpdateBody(dt, up);
        PlaceFeet(up);
    }

    void UpdateSteps(float dt, Vector3 flatVelocity)
    {
        foreach (var leg in legs)
        {
            if (leg.target == null || !leg.stepping) continue;
            if (leg.hesitateLeft > 0f && leg.progress >= leg.hesitateAt) leg.hesitateLeft -= dt;
            else leg.progress += dt / Mathf.Max(0.01f, leg.duration);

            // Keep aiming where the body will be when the foot lands, so turns and speed changes are followed.
            float remaining = Mathf.Max(0f, 1f - leg.progress) * leg.duration;
            AimStep(leg, flatVelocity, remaining);

            if (leg.progress >= 1f) Land(leg);
        }
    }

    // Where a stepping foot lands: ahead of where its rest point will be at landing, on the ground, and within
    // reach of where its hip will be then.
    void AimStep(Leg leg, Vector3 flatVelocity, float remaining)
    {
        Vector3 direction = flatVelocity.sqrMagnitude > 1e-4f ? flatVelocity.normalized : Vector3.zero;
        Vector3 travel = flatVelocity * remaining;
        Vector3 aim = transform.TransformPoint(leg.restLocal) + travel + direction * leg.lead;
        GroundFoot(leg, aim, out leg.to, out leg.toNormal);
        if (leg.hip != null) leg.to = WithinReach(leg, leg.to, leg.hip.position + travel);
    }

    void Land(Leg leg)
    {
        leg.stepping = false;
        leg.foot = leg.to;
        leg.footNormal = leg.toNormal;
        leg.footRotation = transform.rotation * leg.restRotation;
        leg.threshold = NewThreshold(leg);
        leg.readyAt = -1f;
        dipTarget -= landDip * Scale * (0.5f + (float)rng.NextDouble());
    }

    void StartSteps(float dt, Vector3 up, Vector3 flatVelocity, float speed, float run)
    {
        int airborne = 0;
        foreach (var leg in legs) if (leg.target != null && leg.stepping) airborne++;

        bool moving = speed > 0.3f * Scale;
        float stride = Mathf.Lerp(1f, runStrideScale, run) * Scale;
        candidates.Clear();
        foreach (var leg in legs)
        {
            if (leg.target == null || leg.stepping) continue;
            leg.idle = moving ? 0f : leg.idle + dt;

            Vector3 rest;
            GroundFoot(leg, transform.TransformPoint(leg.restLocal), out rest, out _);
            float error = Vector3.ProjectOnPlane(rest - leg.foot, up).magnitude;
            float limit = leg.threshold * stride;
            bool overstretched = Overstretched(leg);
            bool due = error > limit || overstretched || (leg.idle > settleTime && error > 0.25f * limit);
            if (!due) { leg.readyAt = -1f; continue; }
            if (leg.readyAt < 0f) leg.readyAt = clock + Range(0f, stepDelayMax);
            if (overstretched || error > limit * forceStepFactor || clock >= leg.readyAt) candidates.Add(leg);
        }

        // The most stretched legs first; no fixed order or pairs.
        candidates.Sort((a, b) => StretchOf(b, up).CompareTo(StretchOf(a, up)));
        foreach (var leg in candidates)
        {
            bool force = Overstretched(leg) || StretchOf(leg, up) > leg.threshold * stride * forceStepFactor;
            if (airborne >= maxAirborne && !force) continue;
            StartStep(leg, flatVelocity, run, stride);
            airborne++;
        }
    }

    float StretchOf(Leg leg, Vector3 up)
    {
        return Vector3.ProjectOnPlane(transform.TransformPoint(leg.restLocal) - leg.foot, up).magnitude;
    }

    // Stretched past maxStretch, or closer to the hip than minStretch: the foot must step (rather than slide).
    bool Overstretched(Leg leg)
    {
        if (leg.hip == null) return false;
        float distance = Vector3.Distance(leg.hip.position, leg.foot);
        float min = Mathf.Min(leg.reach * minStretch, leg.restHipDistance * 0.85f) * Scale;
        return distance > leg.reach * Scale * maxStretch || distance < min;
    }

    // `point` kept between minStretch and maxStretch of the leg's length from `hip`: pulled towards the hip when
    // too far, pushed outward (away from the body, along the leg's rest direction) when too close.
    Vector3 WithinReach(Leg leg, Vector3 point, Vector3 hip)
    {
        float max = leg.reach * Scale * maxStretch;
        // Never more than 85 % of the foot's distance in the rest pose, so a foot at rest is not pushed.
        float min = Mathf.Min(leg.reach * minStretch, leg.restHipDistance * 0.85f) * Scale;
        min = Mathf.Min(min, max * 0.95f);
        Vector3 offset = point - hip;
        if (offset.magnitude > max) return hip + offset.normalized * max;
        if (offset.magnitude < min)
        {
            // Solve |offset + outward * x| = min for x >= 0.
            Vector3 outward = Outward(leg);
            float b = Vector3.Dot(offset, outward);
            float c = offset.sqrMagnitude - min * min;
            float x = -b + Mathf.Sqrt(Mathf.Max(0f, b * b - c));
            return point + outward * x;
        }
        return point;
    }

    // Away from the body, level: from the Stalker's centre line towards the leg's rest point.
    Vector3 Outward(Leg leg)
    {
        Vector3 local = leg.restLocal;
        local.y = 0f;
        if (local.sqrMagnitude < 1e-6f) local = Vector3.right;
        return transform.TransformDirection(local.normalized);
    }

    void StartStep(Leg leg, Vector3 flatVelocity, float run, float stride)
    {
        leg.stepping = true;
        leg.idle = 0f;
        leg.progress = 0f;
        leg.from = leg.hasShown ? leg.shown : leg.foot;   // where the foot is drawn, so the step does not start with a jump
        leg.rotFrom = leg.footRotation;
        leg.duration = Mathf.Lerp(stepTimeWalk, stepTimeRun, run) * Jitter(timeJitter);
        leg.lift = liftHeight * Scale * Mathf.Lerp(1f, runLiftScale, run) * Jitter(liftJitter);
        leg.lead = flatVelocity.sqrMagnitude > 1e-4f ? leg.threshold * stride * stepLead : 0f;

        if (rng.NextDouble() < hesitationChance)
        {
            leg.hesitateAt = Range(0.25f, 0.7f);
            leg.hesitateLeft = Range(hesitationTime.x, hesitationTime.y);
        }
        else
        {
            leg.hesitateAt = 2f;
            leg.hesitateLeft = 0f;
        }

        leg.overshootDir = flatVelocity.sqrMagnitude > 1e-4f ? flatVelocity.normalized : Vector3.zero;
        leg.overshoot = Range(0f, overshootDistance) * Scale;
        AimStep(leg, flatVelocity, leg.duration);
    }

    void UpdateBody(float dt, Vector3 up)
    {
        if (body == null) return;
        float height = 0f;
        Vector3 normal = Vector3.zero;
        int count = 0;
        // Only planted feet: a lifted foot's landing spot is re-aimed every frame and would make the body bob.
        foreach (var leg in legs)
        {
            if (leg.target == null || leg.stepping) continue;
            Vector3 ground = leg.foot - up * FootLift(leg);
            height += Vector3.Dot(ground - transform.position, up);
            normal += leg.footNormal;
            count++;
        }
        float smooth = 1f - Mathf.Exp(-bodySmoothing * dt);
        if (count > 0)
        {
            float wanted = Mathf.Clamp(height / count * bodyFollowHeight, -maxBodyOffset * Scale, maxBodyOffset * Scale);
            bodyHeight = Mathf.Lerp(bodyHeight, wanted, smooth);
            Quaternion tilt = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(up, normal.normalized), bodyTilt);
            bodyTiltShown = Quaternion.Slerp(bodyTiltShown, tilt, smooth);
        }
        dipTarget = Mathf.Lerp(dipTarget, 0f, 1f - Mathf.Exp(-dipRecovery * dt));
        dip = Mathf.Lerp(dip, dipTarget, 1f - Mathf.Exp(-12f * dt));

        Transform parent = body.parent;
        Vector3 offset = up * (bodyHeight + dip + (bodyHeightOffset - BodyDrop()) * Scale);
        body.localPosition = bodyBasePosition + (parent != null ? parent.InverseTransformVector(offset) : offset);
        Quaternion parentRotation = parent != null ? parent.rotation : Quaternion.identity;
        body.localRotation = Quaternion.Inverse(parentRotation) * (bodyTiltShown * parentRotation * bodyBaseRotation);
    }

    void PlaceFeet(Vector3 up)
    {
        foreach (var leg in legs)
        {
            if (leg.target == null) continue;
            Vector3 position;
            Quaternion rotation;
            if (leg.stepping)
            {
                float p = Mathf.Clamp01(leg.progress);
                if (stutterSteps > 0 && p < 1f) p = Mathf.Floor(p * stutterSteps) / stutterSteps;
                float across = stepCurve.Evaluate(p);
                // Past the spot near the end of the step, then pulled back onto it.
                float bump = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 0.85f, p)) * (1f - Mathf.InverseLerp(0.85f, 1f, p));
                float lift = leg.lift * liftCurve.Evaluate(p);
                position = Vector3.LerpUnclamped(leg.from, leg.to, across)
                           + up * lift
                           + Outward(leg) * (lift * outwardSwing)
                           + leg.overshootDir * (leg.overshoot * bump);
                rotation = Quaternion.Slerp(leg.rotFrom, transform.rotation * leg.restRotation, across);
            }
            else
            {
                position = leg.foot;
                rotation = leg.footRotation;
            }
            // Never out of reach (the body can move faster than a step in a single frame), never too close to the hip.
            if (leg.hip != null) position = WithinReach(leg, position, leg.hip.position);
            leg.target.SetPositionAndRotation(position, rotation);
            leg.shown = position;
            leg.hasShown = true;
        }
    }

    // ---------- Twitching bones, after the rig ----------

    void LateUpdate()
    {
        if (!ready) return;
        float dt = Time.deltaTime;
        if (!restMeasured)
        {
            // The first frame after the animated pose and the rig: every foot is still at its rest point.
            restMeasured = true;
            foreach (var leg in legs)
                if (leg.target != null && leg.hip != null)
                    leg.restHipDistance = Vector3.Distance(leg.hip.position, leg.target.position) / Scale;
        }
        if (useOwnSolver)
            foreach (var leg in legs)
                if (leg.target != null && leg.bones != null) SolveLeg(leg);
        foreach (var t in twitches)
        {
            if (t == null || t.bone == null) continue;
            // The Animator writes most bones every frame; a bone it does not write still holds last frame's twitch.
            Quaternion current = t.bone.localRotation;
            Quaternion baseRotation = t.hasWritten && current == t.written ? t.baseRotation : current;

            if (t.twitching)
            {
                t.left -= dt;
                if (t.left <= 0f) { t.twitching = false; t.goal = Quaternion.identity; }
            }
            else if (Chance(t.chancePerSecond, dt))
            {
                t.twitching = true;
                t.left = Range(t.holdTime.x, t.holdTime.y);
                t.goal = Quaternion.Euler(Range(-t.maxAngle, t.maxAngle), Range(-t.maxAngle, t.maxAngle), Range(-t.maxAngle, t.maxAngle));
            }
            t.shown = t.snap ? t.goal : Quaternion.Slerp(t.shown, t.goal, 1f - Mathf.Exp(-15f * dt));

            Quaternion drift = Quaternion.identity;
            if (t.drift > 0f)
            {
                float s = clock * t.driftSpeed + t.noiseSeed;
                drift = Quaternion.Euler((Mathf.PerlinNoise(s, 0.1f) - 0.5f) * 2f * t.drift,
                                         (Mathf.PerlinNoise(0.3f, s) - 0.5f) * 2f * t.drift,
                                         (Mathf.PerlinNoise(s, s + 7.7f) - 0.5f) * 2f * t.drift);
            }
            Quaternion result = baseRotation * t.shown * drift;
            t.bone.localRotation = result;
            t.baseRotation = baseRotation;
            t.written = result;
            t.hasWritten = true;
        }
    }

    // ---------- The leg solver ----------

    // FABRIK from the hip to the target, run on the bones after the Animator has written the pose. It starts from
    // last frame's solved shape (kept relative to the hip's parent, so it moves and turns with the body), pulled a
    // little towards the animated pose, so the solution changes smoothly from frame to frame and keeps the bend
    // the pose has. Then each bone is turned (shortest turn, so no twist is added) to point at its solved child.
    void SolveLeg(Leg leg)
    {
        Transform[] bones = leg.bones;
        int n = bones.Length;
        if (n < 2) return;
        Transform space = bones[0].parent;

        float total = 0f;
        for (int i = 0; i < n - 1; i++)
        {
            leg.lengths[i] = Vector3.Distance(bones[i].position, bones[i + 1].position);
            total += leg.lengths[i];
        }

        Vector3[] p = leg.work;
        Vector3[] pose = leg.pose;
        for (int i = 0; i < n; i++)
        {
            pose[i] = bones[i].position;
            if (!leg.hasSolved || space == null) p[i] = pose[i];
            else p[i] = Vector3.Lerp(space.TransformPoint(leg.solved[i]), pose[i], poseAttraction);
        }

        Vector3 root = bones[0].position;
        Vector3 goal = leg.target.position;
        if (Vector3.Distance(root, goal) >= total)
        {
            // Out of reach: straight towards it.
            Vector3 direction = (goal - root).normalized;
            p[0] = root;
            for (int i = 1; i < n; i++) p[i] = p[i - 1] + direction * leg.lengths[i - 1];
        }
        else
        {
            float tolerance = 0.001f * total;
            for (int pass = 0; pass < solverIterations; pass++)
            {
                p[n - 1] = goal;
                for (int i = n - 2; i >= 0; i--)
                    p[i] = p[i + 1] + (p[i] - p[i + 1]).normalized * leg.lengths[i];
                p[0] = root;
                for (int i = 1; i < n; i++)
                    p[i] = p[i - 1] + (p[i] - p[i - 1]).normalized * leg.lengths[i - 1];
                if (bendHint > 0f) KeepBend(p, pose, n);
                if ((p[n - 1] - goal).sqrMagnitude < tolerance * tolerance) break;
            }
        }

        // Turn the bones. Each bone's twist is taken from the leg's bend plane (its normal is the second axis), the
        // same way in the pose and in the solved leg, so twist follows the leg's shape instead of jumping when a
        // bone points far from its pose direction (a shortest-turn rotation is unstable near half a turn).
        Vector3 poseNormal = LegNormal(pose, n, leg.poseNormal);
        Vector3 normal = LegNormal(p, n, leg.solvedNormal);
        leg.poseNormal = poseNormal;
        leg.solvedNormal = normal;
        Quaternion[] poseRotation = leg.poseRotation;
        for (int i = 0; i < n; i++) poseRotation[i] = bones[i].rotation;
        for (int i = 0; i < n - 1; i++)
        {
            Vector3 from = pose[i + 1] - pose[i];
            Vector3 to = p[i + 1] - p[i];
            if (from.sqrMagnitude < 1e-8f || to.sqrMagnitude < 1e-8f) continue;
            Quaternion delta = Quaternion.LookRotation(to, normal) * Quaternion.Inverse(Quaternion.LookRotation(from, poseNormal));
            bones[i].rotation = delta * poseRotation[i];
        }

        if (space != null)
            for (int i = 0; i < n; i++) leg.solved[i] = space.InverseTransformPoint(bones[i].position);
        leg.hasSolved = true;
    }

    // The normal of the plane the leg bends in: hip-to-tip line crossed with the joints' average offset from it.
    // A straight leg has no bend plane; then the last one is kept.
    static Vector3 LegNormal(Vector3[] joints, int n, Vector3 last)
    {
        Vector3 axis = joints[n - 1] - joints[0];
        if (axis.sqrMagnitude < 1e-8f) return last;
        axis.Normalize();
        Vector3 bend = Vector3.zero;
        for (int i = 1; i < n - 1; i++) bend += Vector3.ProjectOnPlane(joints[i] - joints[0], axis);
        Vector3 normal = Vector3.Cross(axis, bend);
        if (normal.sqrMagnitude < 1e-6f) return last.sqrMagnitude > 0.5f ? last : Vector3.Cross(axis, Vector3.up).normalized;
        return normal.normalized;
    }

    // Turns each inner joint around the line through its two neighbours (which keeps both bone lengths) so it
    // sits on the same side of that line as the same joint in the animated pose.
    void KeepBend(Vector3[] p, Vector3[] pose, int n)
    {
        for (int i = 1; i < n - 1; i++)
        {
            Vector3 axis = p[i + 1] - p[i - 1];
            Vector3 poseAxis = pose[i + 1] - pose[i - 1];
            if (axis.sqrMagnitude < 1e-8f || poseAxis.sqrMagnitude < 1e-8f) continue;
            axis.Normalize();
            Vector3 current = Vector3.ProjectOnPlane(p[i] - p[i - 1], axis);
            Vector3 wanted = Vector3.ProjectOnPlane(Vector3.ProjectOnPlane(pose[i] - pose[i - 1], poseAxis.normalized), axis);
            if (current.sqrMagnitude < 1e-8f || wanted.sqrMagnitude < 1e-8f) continue;
            float angle = Vector3.SignedAngle(current, wanted, axis) * bendHint;
            p[i] = p[i - 1] + Quaternion.AngleAxis(angle, axis) * (p[i] - p[i - 1]);
        }
    }

    // ---------- Helpers ----------

    // The foot's world position on the ground below (or above) `point`: the ground plus the foot's rest height.
    void GroundFoot(Leg leg, Vector3 point, out Vector3 foot, out Vector3 normal)
    {
        Vector3 up = transform.up;
        float s = Scale;
        if (Physics.Raycast(point + up * (rayHeight * s), -up, out RaycastHit hit, (rayHeight + rayDepth) * s, groundMask, QueryTriggerInteraction.Ignore))
        {
            foot = hit.point + up * FootLift(leg);
            normal = hit.normal;
        }
        else
        {
            foot = point + up * FootLift(leg);
            normal = up;
        }
    }

    // A planted foot's target height above the ground, metres.
    float FootLift(Leg leg) => (feetOnGround ? footClearance : leg.restHeight) * Scale;

    // How far the body is lowered so the pose's feet reach the ground: the targets' average height above the
    // Stalker's pivot in the scene, less the height they now keep (metres at the start scale).
    float BodyDrop()
    {
        if (!lowerBodyToFeet || !feetOnGround) return 0f;
        float sum = 0f;
        int count = 0;
        foreach (var leg in legs)
            if (leg.target != null) { sum += leg.restHeight; count++; }
        return count > 0 ? sum / count - footClearance : 0f;
    }

    float NewThreshold(Leg leg) => stepDistance * leg.stepScale * Jitter(distanceJitter);
    float Range(float min, float max) => min + (float)rng.NextDouble() * (max - min);
    float Jitter(float amount) => 1f + Range(-amount, amount);
    bool Chance(float perSecond, float dt) => perSecond > 0f && rng.NextDouble() < perSecond * dt;

    // ---------- Episode reset (stage 5b) ----------

    public int ResetOrder => EpisodeResetOrder.Stalker + 10;   // after StalkerMove has put the body back
    public void CaptureEpisodeStart() { }
    public void ResetForEpisode(EpisodeInfo episode)
    {
        if (ready) Restart();
    }

    // ---------- The player loop step ----------

    static readonly List<StalkerLegs> active = new List<StalkerLegs>();
    static bool stepInstalled;
    struct StalkerLegsStep { }

    static void RunStep()
    {
        float dt = Time.deltaTime;
        for (int i = active.Count - 1; i >= 0; i--)
        {
            var legs = active[i];
            if (legs == null) { active.RemoveAt(i); continue; }
            if (legs.isActiveAndEnabled) legs.Tick(dt);
        }
    }

    void Update()
    {
        if (!stepInstalled) Tick(Time.deltaTime);   // fallback when the step could not be inserted (one frame of foot slide)
    }

    static void EnsureLoopStep()
    {
        if (stepInstalled) return;
        PlayerLoopSystem loop = PlayerLoop.GetCurrentPlayerLoop();
        RemoveStep(ref loop);   // a stale one from an earlier play session
        var step = new PlayerLoopSystem { type = typeof(StalkerLegsStep), updateDelegate = RunStep };
        if (InsertBefore(ref loop, typeof(PreLateUpdate.DirectorUpdateAnimationBegin), step))
        {
            PlayerLoop.SetPlayerLoop(loop);
            stepInstalled = true;
        }
        else
        {
            Debug.LogWarning("StalkerLegs: could not insert its player loop step; the legs update in Update instead.");
        }
    }

    static bool InsertBefore(ref PlayerLoopSystem system, Type before, PlayerLoopSystem step)
    {
        if (system.subSystemList == null) return false;
        for (int i = 0; i < system.subSystemList.Length; i++)
        {
            if (system.subSystemList[i].type == before)
            {
                var list = new List<PlayerLoopSystem>(system.subSystemList);
                list.Insert(i, step);
                system.subSystemList = list.ToArray();
                return true;
            }
            if (InsertBefore(ref system.subSystemList[i], before, step)) return true;
        }
        return false;
    }

    static void RemoveStep(ref PlayerLoopSystem system)
    {
        if (system.subSystemList == null) return;
        var list = new List<PlayerLoopSystem>(system.subSystemList);
        list.RemoveAll(s => s.type == typeof(StalkerLegsStep));
        for (int i = 0; i < list.Count; i++)
        {
            var sub = list[i];
            RemoveStep(ref sub);
            list[i] = sub;
        }
        system.subSystemList = list.ToArray();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ClearStatics()
    {
        active.Clear();
        stepInstalled = false;
    }

    // ---------- Scene view help ----------

    void OnDrawGizmosSelected()
    {
        if (legs == null) return;
        foreach (var leg in legs)
        {
            if (leg == null || leg.target == null) continue;
            if (ready)
            {
                Gizmos.color = Color.yellow;
                Gizmos.DrawWireSphere(transform.TransformPoint(leg.restLocal), 0.25f * Scale);
                Gizmos.color = leg.stepping ? Color.red : Color.green;
                Gizmos.DrawSphere(leg.stepping ? leg.to : leg.foot, 0.2f * Scale);
                if (leg.hip != null)
                {
                    Gizmos.color = new Color(0f, 1f, 1f, 0.25f);
                    Gizmos.DrawWireSphere(leg.hip.position, leg.reach * Scale * maxStretch);
                }
            }
            else
            {
                Gizmos.color = Color.green;
                Gizmos.DrawWireSphere(leg.target.position, 0.25f);
            }
        }
    }
}
