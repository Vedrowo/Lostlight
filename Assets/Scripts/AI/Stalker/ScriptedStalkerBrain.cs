using UnityEngine;

// The original hand-written Stalker logic, moved here in stage 2, plus one deliberate change (D18):
// the chase can be lost when the player is no longer seen or heard. It is the baseline
// that a learned brain will be compared against.
public class ScriptedStalkerBrain : IStalkerBrain
{
    readonly StalkerMove owner;
    readonly StalkerPerception perception;
    readonly StalkerMemory memory;
    readonly StalkerState state;
    readonly StalkerActions actions;

    public ScriptedStalkerBrain(StalkerMove owner, StalkerPerception perception, StalkerMemory memory,
                                StalkerState state, StalkerActions actions)
    {
        this.owner = owner;
        this.perception = perception;
        this.memory = memory;
        this.state = state;
        this.actions = actions;
    }

    // Whether the player was seen or heard this frame.
    bool perceivedThisFrame;

    public void Think(Transform player)
    {
        perceivedThisFrame = false;
        if (owner.constantlySearchForTarget)
            UpdateTarget();

        if (state.IsChasing && memory.CurrentTarget != null)
        {
            // While the player is sensed, run at them (leading their movement). When they are not,
            // run to where they were last sensed; after chasePersistence seconds the chase is lost.
            if (perceivedThisFrame)
                actions.ChaseStep(memory.CurrentTarget);
            else
                actions.RunTo(memory.LastSeenPosition);

            TryStartAttack();
        }
        else if (state.IsChasing)
        {
            actions.SearchStep();
            if (Time.time > state.SearchStartTime + owner.searchDuration)
                state.EndSearch();
        }
        else
        {
            actions.PatrolStep(player);
        }
    }

    // Decide whether the player is detected, still tracked, or lost.
    void UpdateTarget()
    {
        Transform target = perception.Player;
        if (target == null) return;
        if (Time.time < state.ActivationTime + 0.1f)
            return;

        var percept = perception.SensePlayer(target);
        bool perceived = percept.CanSee || percept.CanHear;
        if (perceived)
        {
            // Seen or heard: the Stalker knows where the player is right now.
            memory.RecordSighting(target.position, Time.time);
            perceivedThisFrame = true;
        }

        perception.LogSensesIfChanged(percept);

        if (perceived)
        {
            state.EnterChase(target, percept);
        }
        else if (state.IsChasing && !state.IsSearching && Time.time > memory.LastSeenTime + owner.chasePersistence)
        {
            state.LosePlayer(percept.Distance);
        }
    }

    void TryStartAttack()
    {
        Transform target = memory.CurrentTarget;
        if (target != null && Time.time >= state.LastAttackTime + owner.attackCooldown && !state.IsAttacking)
        {
            float dist = perception.DistanceTo(target);
            if (dist <= owner.attackStartRange)
            {
                actions.StartAttack(target);
                state.LastAttackTime = Time.time;
            }
        }
    }
}
