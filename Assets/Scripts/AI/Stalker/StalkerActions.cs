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
    int currentDynamicPatrolIndex = -1;
    readonly List<int> currentNearbyPatrolIndices = new List<int>();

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

        agent.speed = owner.speed;
        agent.acceleration = 8f;
        agent.angularSpeed = 300f;
        agent.stoppingDistance = 1f;
        agent.updateRotation = true;

        currentDynamicPatrolIndex = -1;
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
        float maxRadius = Mathf.Max(0.1f, owner.attackStartRange - 0.5f - 0.2f);
        float radius = Mathf.Min(owner.bodyRadius, maxRadius);
        float height = Mathf.Max(owner.bodyHeight, radius * 2f);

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

    public void WhileDormant(Transform player)
    {
        if (owner.patrolWhenUnactivated)
            PatrolStep(player);
        else
        {
            if (agent != null)
            {
                agent.isStopped = true;
                agent.ResetPath();
            }
            currentDynamicPatrolIndex = -1;
        }
    }

    // Run at the target, leading it by its velocity.
    // (The original DoChase also had a branch for a null target; it could not run, since a chase step
    // only happens with a target, and it was removed in stage 2.)
    public void ChaseStep(Transform target)
    {
        agent.speed = owner.speed * owner.chaseSpeedMultiplier;
        agent.isStopped = false;

        Vector3 targetVelocity = perception.TargetVelocity(target);

        float dist = Vector3.Distance(owner.transform.position, target.position);
        float predictionTime = Mathf.Clamp(dist / (agent.speed + targetVelocity.magnitude + 0.1f), 0.05f, 1.0f);
        Vector3 predictedPosition = target.position + targetVelocity * predictionTime;

        NavMeshHit hit;
        Vector3 navDestination = target.position;
        if (NavMesh.SamplePosition(predictedPosition, out hit, 2f, NavMesh.AllAreas))
            navDestination = hit.position;
        else if (NavMesh.SamplePosition(target.position, out hit, 2f, NavMesh.AllAreas))
            navDestination = hit.position;

        agent.SetDestination(navDestination);
    }

    // Run at chase speed to a position (the last known position when the player is not sensed).
    public void RunTo(Vector3 position)
    {
        agent.speed = owner.speed * owner.chaseSpeedMultiplier;
        agent.isStopped = false;
        agent.SetDestination(position);
    }

    // Walk to random points around the last known position.
    public void SearchStep()
    {
        agent.speed = owner.speed;

        searchTimer += Time.deltaTime;
        if (searchTimer >= owner.searchPointInterval || !agent.hasPath)
        {
            searchTimer = 0f;
            for (int i = 0; i < 10; i++)
            {
                Vector3 rand = memory.LastSeenPosition + Random.insideUnitSphere * owner.searchRadius;
                NavMeshHit hit;
                if (NavMesh.SamplePosition(rand, out hit, 4f, NavMesh.AllAreas))
                {
                    agent.SetDestination(hit.position);
                    break;
                }
            }
        }
    }

    public void ResetSearchTimer() => searchTimer = 0f;

    public void ClearPath() => agent.ResetPath();

    // Walk between patrol points near the player's true position (existing behaviour).
    public void PatrolStep(Transform playerTransform)
    {
        Transform[] patrolPoints = owner.patrolPoints;
        agent.speed = owner.speed;

        if (patrolPoints == null || patrolPoints.Length == 0)
        {
            agent.ResetPath();
            return;
        }

        if (currentDynamicPatrolIndex >= 0 && playerTransform != null)
        {
            float distFromPlayer = Vector3.Distance(playerTransform.position, patrolPoints[currentDynamicPatrolIndex].position);
            if (distFromPlayer > owner.patrolRadiusAroundPlayer)
            {
                currentDynamicPatrolIndex = -1;
                agent.ResetPath();
            }
        }

        currentNearbyPatrolIndices.Clear();
        if (playerTransform != null)
        {
            for (int i = 0; i < patrolPoints.Length; i++)
            {
                if (patrolPoints[i] == null) continue;
                float d = Vector3.Distance(playerTransform.position, patrolPoints[i].position);
                if (d <= owner.patrolRadiusAroundPlayer)
                    currentNearbyPatrolIndices.Add(i);
            }
        }

        if (currentNearbyPatrolIndices.Count == 0)
        {
            for (int i = 0; i < patrolPoints.Length; i++)
                if (patrolPoints[i] != null)
                    currentNearbyPatrolIndices.Add(i);
        }

        if (currentDynamicPatrolIndex < 0 && currentNearbyPatrolIndices.Count > 0)
        {
            currentDynamicPatrolIndex = currentNearbyPatrolIndices[Random.Range(0, currentNearbyPatrolIndices.Count)];
            agent.SetDestination(patrolPoints[currentDynamicPatrolIndex].position);
            return;
        }

        if (!agent.hasPath)
        {
            if (currentNearbyPatrolIndices.Count > 0)
            {
                currentDynamicPatrolIndex = currentNearbyPatrolIndices[Random.Range(0, currentNearbyPatrolIndices.Count)];
                agent.SetDestination(patrolPoints[currentDynamicPatrolIndex].position);
            }
            return;
        }

        if (!agent.pathPending && agent.remainingDistance <= owner.waypointTolerance)
        {
            int nextIndex = currentDynamicPatrolIndex;
            if (currentNearbyPatrolIndices.Count > 1)
            {
                int attempts = 0;
                while (nextIndex == currentDynamicPatrolIndex && attempts < 6)
                {
                    nextIndex = currentNearbyPatrolIndices[Random.Range(0, currentNearbyPatrolIndices.Count)];
                    attempts++;
                }
            }
            currentDynamicPatrolIndex = nextIndex;
            agent.SetDestination(patrolPoints[currentDynamicPatrolIndex].position);
        }
    }

    public void ResetPatrolRoute() => currentDynamicPatrolIndex = -1;

    public void WarpTo(Vector3 worldPosition)
    {
        if (agent != null)
        {
            agent.Warp(worldPosition);
            agent.ResetPath();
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

    IEnumerator AttackRoutine(Transform target)
    {
        if (target == null || state.IsStunned) yield break;

        state.IsAttacking = true;
        agent.isStopped = true;

        RunLog.Event("stalker.attack_start")
            .Num("dist", Vector3.Distance(owner.transform.position, target.position))
            .Send();

        Animator animator = owner.animator;
        if (animator != null)
            animator.SetBool(owner.attackBoolName, true);

        float timer = 0f;
        bool hitLanded = false;

        while (timer < owner.attackLockDuration)
        {
            if (target == null) { state.IsAttacking = false; yield break; }

            Vector3 dir = target.position - owner.transform.position;
            dir.y = 0;
            if (dir.magnitude > 0.1f)
                agent.Move(dir.normalized * owner.attackSnapSpeed * Time.deltaTime);

            float nowDist = Vector3.Distance(owner.transform.position, target.position);
            if (nowDist <= owner.attackStartRange)
            {
                if (owner.killOnAttack) TryKillTarget(target);
                hitLanded = true;
                break;
            }

            timer += Time.deltaTime;
            yield return null;
        }

        bool bufferedHit = false;
        if (!hitLanded)
        {
            float finalDist = Vector3.Distance(owner.transform.position, target.position);
            if (finalDist <= owner.attackRangeBuffered + 0.5f)
            {
                bufferedHit = true;
                if (owner.killOnAttack) TryKillTarget(target);
            }
        }

        RunLog.Event("stalker.attack_end")
            .Bool("connected", hitLanded || bufferedHit)
            .Bool("buffered", bufferedHit)
            .Send();

        agent.isStopped = false;

        if (animator != null)
            animator.SetBool(owner.attackBoolName, false);

        state.IsAttacking = false;
    }

    // First catch starts the capture sequence; later hits deal 1 damage.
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

    public void OnActivated()
    {
        if (agent != null)
            agent.isStopped = false;

        Animator animator = owner.animator;
        if (animator != null)
        {
            if (!string.IsNullOrEmpty(owner.triggeredBoolName))
                animator.SetBool(owner.triggeredBoolName, true);
        }

        if (owner.activationPromptUI != null)
            owner.StartCoroutine(ShowPrompt());
    }

    IEnumerator ShowPrompt()
    {
        owner.activationPromptUI.SetActive(true);
        yield return new WaitForSeconds(owner.promptDuration);
        owner.activationPromptUI.SetActive(false);
    }

    public void Scream()
    {
        owner.scream.Play();
        NoiseSystem.Emit(owner.transform.position, owner.screamNoise, NoiseSource.Stalker, "stalker_scream");
    }

    public void OnStunned()
    {
        if (agent != null)
        {
            agent.isStopped = true;
            agent.ResetPath();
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

        animator.SetBool("isStunned", state.IsStunned);

        if (state.IsStunned)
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

    public void UpdateFootsteps()
    {
        bool isMoving = agent.velocity.magnitude > 0.1f && agent.remainingDistance > agent.stoppingDistance;

        if (!isMoving)
        {
            stepTimer = 0f;
            return;
        }

        float currentStepInterval = owner.stepInterval;
        if (state.IsChasing)
            currentStepInterval *= 0.7f;

        stepTimer += Time.deltaTime;

        if (stepTimer >= currentStepInterval)
        {
            NoiseSystem.Emit(owner.transform.position,
                state.IsChasing ? owner.chaseFootstepNoise : owner.footstepNoise,
                NoiseSource.Stalker, state.IsChasing ? "stalker_footstep_run" : "stalker_footstep");

            if (owner.footstepSounds.Length > 0 && owner.audioSource != null)
            {
                AudioClip clip = owner.footstepSounds[Random.Range(0, owner.footstepSounds.Length)];
                owner.audioSource.pitch = state.IsChasing ? 1.2f : 1.0f;
                owner.audioSource.PlayOneShot(clip, owner.footstepVolume);
            }

            stepTimer = 0f;
        }
    }
}
