using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Sensors;
using UnityEngine;

// Roadmap stage 0 only: a trivial agent that learns to walk to a target on a flat square.
// Used to prove that the ML-Agents package and the Python trainer work together in this project.
// Not part of the game. Safe to delete once real training works.
public class SmokeRollerAgent : Agent
{
    public Transform target;
    public float moveSpeed = 4f;
    public float arenaHalfSize = 4.5f;
    public float reachDistance = 0.8f;

    public override void OnEpisodeBegin()
    {
        transform.localPosition = RandomPoint();
        do
        {
            target.localPosition = RandomPoint();
        }
        while (Vector3.Distance(target.localPosition, transform.localPosition) < 2f);
    }

    public override void CollectObservations(VectorSensor sensor)
    {
        sensor.AddObservation(transform.localPosition.x / arenaHalfSize);
        sensor.AddObservation(transform.localPosition.z / arenaHalfSize);
        sensor.AddObservation(target.localPosition.x / arenaHalfSize);
        sensor.AddObservation(target.localPosition.z / arenaHalfSize);
    }

    public override void OnActionReceived(ActionBuffers actions)
    {
        var move = new Vector3(
            Mathf.Clamp(actions.ContinuousActions[0], -1f, 1f), 0f,
            Mathf.Clamp(actions.ContinuousActions[1], -1f, 1f));

        Vector3 pos = transform.localPosition + move * moveSpeed * Time.fixedDeltaTime;
        pos.x = Mathf.Clamp(pos.x, -arenaHalfSize, arenaHalfSize);
        pos.z = Mathf.Clamp(pos.z, -arenaHalfSize, arenaHalfSize);
        transform.localPosition = pos;

        if (MaxStep > 0)
            AddReward(-1f / MaxStep);

        if (Vector3.Distance(transform.localPosition, target.localPosition) < reachDistance)
        {
            AddReward(1f);
            EndEpisode();
        }
    }

    public override void Heuristic(in ActionBuffers actionsOut)
    {
        var a = actionsOut.ContinuousActions;
        a[0] = Input.GetAxisRaw("Horizontal");
        a[1] = Input.GetAxisRaw("Vertical");
    }

    Vector3 RandomPoint()
    {
        float r = arenaHalfSize - 0.5f;
        return new Vector3(Random.Range(-r, r), 0.5f, Random.Range(-r, r));
    }
}
