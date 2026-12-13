using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// Where the player and the Stalker start an episode (roadmap stage 5c, D45, Documentation/STAGE5_PLAN.md 3.5).
// The episode manager chooses the start from the episode's seed and preset before the resets run; the player
// and Stalker resets then put their characters here instead of where the scene placed them. A game rule of the
// training setup, not something either AI reads: it is set before the episode and never says where the other
// character is during it.
//
// Presets:
//   "scene": the positions the scene placed them at (the 5b behaviour; the trace harness uses it).
//   "game":  the player where the game starts them (the scene's position and facing, as a person starting the game;
//            owner, 2026-12-06), the Stalker on a random point of its own NavMesh inside a zone, at least
//            MinStalkerDistance away from the player and connected by NavMesh to where the scene placed it; random facing.
//   "random": as "game", but the player too on a random point of the Humanoid NavMesh inside a zone (not a Lair
//            zone), connected to the scene's position; random facing (the stage 5c "game" preset).
// Later presets (short scenarios for stage 7) are added here when stage 7 needs them.
public static class EpisodeStarts
{
    public const string Scene = "scene";
    public const string Game = "game";
    public const string Random = "random";

    // PROPOSED values (D45: at least 60 m).
    public static float MinStalkerDistance = 60f;
    const int Tries = 200;
    const float NavMeshSnap = 3f;

    public struct CharacterStart
    {
        public bool IsSet;
        public Vector3 Position;   // the character's pivot
        public float Yaw;          // degrees
        public string Zone;
    }

    // The start of the current episode, read by the resets. Not set: the scene's own positions.
    public static CharacterStart Player;
    public static CharacterStart Stalker;
    public static string Preset { get; private set; } = Scene;

    // Where the scene placed the characters, taken once before any episode start is applied.
    static bool sceneKnown;
    static Vector3 scenePlayer, sceneStalker;
    static float playerPivotHeight;   // the player's pivot above the ground at its scene position
    static float scenePlayerYaw;      // the camera's facing at the scene position

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    public static void Clear()
    {
        Player = default;
        Stalker = default;
        Preset = Scene;
        sceneKnown = false;
    }

    public static bool IsKnown(string preset) => preset == Scene || preset == Game || preset == Random;

    // Remembers where the scene placed the characters (call once, before the first start is applied).
    public static void CaptureScene()
    {
        var player = Object.FindAnyObjectByType<PlayerMovement>();
        var stalker = Object.FindAnyObjectByType<StalkerMove>();
        sceneKnown = player != null && stalker != null;
        if (!sceneKnown) return;
        scenePlayer = player.transform.position;
        sceneStalker = stalker.transform.position;
        playerPivotHeight = GroundBelow(scenePlayer, out float ground) ? scenePlayer.y - ground : 1f;
        var cam = Object.FindAnyObjectByType<PlayerCam>();
        scenePlayerYaw = cam != null ? cam.transform.eulerAngles.y : player.transform.eulerAngles.y;
    }

    // Chooses the start for an episode. Returns false (and keeps the scene's positions) if the preset is unknown
    // or no valid start was found.
    public static bool Choose(string preset, int seed)
    {
        Player = default;
        Stalker = default;
        Preset = IsKnown(preset) ? preset : Scene;
        if (!IsKnown(preset))
        {
            Debug.LogWarning($"EpisodeStarts: unknown preset \"{preset}\"; using \"{Scene}\".");
            return false;
        }
        if (preset == Scene) return true;
        if (!sceneKnown)
        {
            Debug.LogWarning("EpisodeStarts: no player or Stalker in the scene; using the scene's positions.");
            return false;
        }
        return ChooseStarts(seed, randomPlayer: preset == Random);
    }

    static bool ChooseStarts(int seed, bool randomPlayer)
    {
        var stalkerAgent = Object.FindAnyObjectByType<StalkerMove>()?.GetComponent<NavMeshAgent>();
        int stalkerAgentType = stalkerAgent != null ? stalkerAgent.agentTypeID : 0;
        var humanoid = new NavMeshQueryFilter { agentTypeID = 0, areaMask = NavMesh.AllAreas };
        var stalkerFilter = new NavMeshQueryFilter { agentTypeID = stalkerAgentType, areaMask = NavMesh.AllAreas };

        var playerZones = new List<Zone>();
        var stalkerZones = new List<Zone>();
        foreach (var z in ZoneRegistry.All)
        {
            if (z == null || z.Area <= 0f) continue;
            stalkerZones.Add(z);
            if ((z.tags & ZoneTags.Lair) == 0) playerZones.Add(z);
        }
        // A fixed order (the registry's order depends on the order objects were enabled).
        playerZones.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
        stalkerZones.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
        if (playerZones.Count == 0 || stalkerZones.Count == 0)
        {
            Debug.LogWarning("EpisodeStarts: no zones in the scene; using the scene's positions.");
            return false;
        }

        var rng = new System.Random(unchecked(seed * 486187739 + 17));
        bool playerReference = NavMesh.SamplePosition(scenePlayer, out NavMeshHit pr, NavMeshSnap * 2f, humanoid);
        bool stalkerReference = NavMesh.SamplePosition(sceneStalker, out NavMeshHit sr, NavMeshSnap * 2f, stalkerFilter);
        var path = new NavMeshPath();

        // The player.
        Vector3 playerPoint = default;
        Zone playerZone = null;
        bool found = !randomPlayer;
        if (!randomPlayer) playerPoint = playerReference ? pr.position : scenePlayer;
        for (int i = 0; i < Tries && !found; i++)
        {
            playerZone = PickZone(playerZones, rng);
            if (!PointOnNavMesh(playerZone, rng, humanoid, out playerPoint)) continue;
            found = !playerReference ||
                    (NavMesh.CalculatePath(playerPoint, pr.position, humanoid, path) && path.status == NavMeshPathStatus.PathComplete);
        }
        if (!found)
        {
            Debug.LogWarning("EpisodeStarts: no start found for the player; using the scene's positions.");
            return false;
        }

        // The Stalker.
        Vector3 stalkerPoint = default;
        Zone stalkerZone = null;
        found = false;
        for (int i = 0; i < Tries && !found; i++)
        {
            stalkerZone = PickZone(stalkerZones, rng);
            if (!PointOnNavMesh(stalkerZone, rng, stalkerFilter, out stalkerPoint)) continue;
            Vector3 d = stalkerPoint - playerPoint;
            d.y = 0f;
            if (d.magnitude < MinStalkerDistance) continue;
            found = !stalkerReference ||
                    (NavMesh.CalculatePath(stalkerPoint, sr.position, stalkerFilter, path) && path.status == NavMeshPathStatus.PathComplete);
        }
        if (!found)
        {
            Debug.LogWarning("EpisodeStarts: no start found for the Stalker; using the scene's positions.");
            return false;
        }

        float playerY = GroundBelow(playerPoint, out float ground) ? ground : playerPoint.y;
        Player = randomPlayer
            ? new CharacterStart
            {
                IsSet = true,
                Position = new Vector3(playerPoint.x, playerY + playerPivotHeight, playerPoint.z),
                Yaw = (float)(rng.NextDouble() * 360.0),
                Zone = playerZone.Id
            }
            : new CharacterStart { IsSet = true, Position = scenePlayer, Yaw = scenePlayerYaw, Zone = ZoneRegistry.IdAt(scenePlayer) };
        Stalker = new CharacterStart
        {
            IsSet = true,
            Position = stalkerPoint,
            Yaw = (float)(rng.NextDouble() * 360.0),
            Zone = stalkerZone.Id
        };
        return true;
    }

    // A zone, chosen with probability proportional to its area.
    static Zone PickZone(List<Zone> zones, System.Random rng)
    {
        float total = 0f;
        foreach (var z in zones) total += z.Area;
        float pick = (float)(rng.NextDouble() * total);
        foreach (var z in zones)
        {
            pick -= z.Area;
            if (pick <= 0f) return z;
        }
        return zones[zones.Count - 1];
    }

    // A random point in the zone's footprint, moved onto the NavMesh of the given agent type.
    static bool PointOnNavMesh(Zone zone, System.Random rng, NavMeshQueryFilter filter, out Vector3 point)
    {
        point = default;
        Vector2 half = zone.Size * 0.5f;
        var local = new Vector3((float)(rng.NextDouble() * 2.0 - 1.0) * half.x, 0f, (float)(rng.NextDouble() * 2.0 - 1.0) * half.y);
        Vector3 p = zone.transform.position + Quaternion.Euler(0f, zone.transform.eulerAngles.y, 0f) * local;
        if (GroundBelow(p, out float ground)) p.y = ground;
        if (!NavMesh.SamplePosition(p, out NavMeshHit hit, NavMeshSnap, filter)) return false;
        if (!zone.Contains(hit.position)) return false;
        point = hit.position;
        return true;
    }

    static bool GroundBelow(Vector3 p, out float y)
    {
        y = 0f;
        int mask = LayerMask.GetMask("WhatIsGround");
        if (mask == 0) mask = Physics.DefaultRaycastLayers;
        if (!Physics.Raycast(new Vector3(p.x, p.y + 300f, p.z), Vector3.down, out RaycastHit hit, 1000f, mask, QueryTriggerInteraction.Ignore))
            return false;
        y = hit.point.y;
        return true;
    }

    // Seeds for episodes of a run: a fixed mix of the run seed and the episode number, so neighbouring runs and
    // episodes get unrelated seeds (SplitMix32-style finaliser). Non-negative.
    public static int SeedFor(int runSeed, int episode)
    {
        unchecked
        {
            uint x = (uint)runSeed * 0x9E3779B9u + (uint)episode * 0x85EBCA6Bu + 0x632BE5ABu;
            x ^= x >> 16; x *= 0x7FEB352Du;
            x ^= x >> 15; x *= 0x846CA68Bu;
            x ^= x >> 16;
            return (int)(x & 0x7FFFFFFF);
        }
    }
}
