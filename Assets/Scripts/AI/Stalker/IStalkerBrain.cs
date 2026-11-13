using UnityEngine;

// Decision layer. Called once per frame while the Stalker is active (activated and not stunned).
// Implementations choose what to do using StalkerPerception and StalkerMemory, request mode changes
// from StalkerState, and carry out behaviour through StalkerActions.
//
// Dormancy, activation and the flashlight stun are game rules handled by StalkerState before the brain
// runs, so every brain is subject to them. The learned brain (roadmap stage 7) will implement this
// interface; its exact decision interface is designed then.
public interface IStalkerBrain
{
    void Think(Transform player);
}
