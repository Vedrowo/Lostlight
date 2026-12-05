using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.AI;

// Behaviour-equivalence harness for Stalker refactors (roadmap stage 2 onwards).
// Inert unless the player is launched with:  -stalkerTrace <output file>
//
// Runs MainGame deterministically (fixed frame time, fixed random seed), drives the player with a
// fixed script, and writes the Stalker's full observable state every frame. Two builds that behave
// identically produce byte-identical trace files. See Documentation/CURRENT_ARCHITECTURE.md.
[DefaultExecutionOrder(1000)]
public class StalkerTraceHarness : MonoBehaviour
{
    const float FrameTime = 0.02f;
    const int TotalFrames = 3000; // 60 game seconds
    const int RandomSeed = 12345;

    string outputPath;
    StreamWriter writer;
    readonly StringBuilder sb = new StringBuilder(512);
    int frame;

    StalkerMove stalker;
    NavMeshAgent agent;
    Animator animator;
    PlayerMovement player;
    Rigidbody playerBody;
    PlayerCam playerCam;
    PlayerHealth playerHealth;
    Light flashlight;

    Vector3 stalkerStart;
    int phase;
    float phaseStartTime;
    float escapeSequenceSince = -1f;
    float wobbleStart;
    int pickupsDone;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        var args = System.Environment.GetCommandLineArgs();
        int i = System.Array.IndexOf(args, "-stalkerTrace");
        if (i < 0 || i + 1 >= args.Length) return;

        Time.captureDeltaTime = FrameTime;
        Random.InitState(RandomSeed);

        var go = new GameObject("_StalkerTraceHarness");
        var h = go.AddComponent<StalkerTraceHarness>();
        h.outputPath = args[i + 1];

        int s = System.Array.IndexOf(args, "-stalkerTraceScenario");
        if (s >= 0 && s + 1 < args.Length) h.scenario = args[s + 1];

        if (h.scenario == "reset")
        {
            // Stage 5b check: the default script, three episodes with the same seed, reset in place between them.
            h.scenario = "default";
            h.resetCheck = true;
            var m = EpisodeManager.Create(RandomSeed);
            m.SeedForEpisode = _ => RandomSeed;
            m.maxEpisodeSeconds = 0f;
            m.quitWhenDone = false;
        }
    }

    // "reset" (stage 5b): runs the default script as episodes of at most ResetEpisodeFrames frames (an episode
    // also ends when the game ends it, for example the death in training mode), resetting in place between them
    // with the same seed. Each episode is written under an "EPISODE n" line; all must be identical.
    const int ResetEpisodeFrames = 1500;
    const int ResetEpisodes = 3;
    bool resetCheck;
    bool episodeEnding;
    bool finishAfterThisFrame;
    int episodeNumber = 1;

    void OnEpisodeEnded(EpisodeInfo e, string reason)
    {
        episodeEnding = true;
        writer?.WriteLine($"EPISODE_END {reason} frames={frame}");
        if (e.Episode >= ResetEpisodes) finishAfterThisFrame = true;   // after this frame's line, like the others
    }

    void OnEpisodeStarted(EpisodeInfo e)
    {
        episodeEnding = false;
        episodeNumber = e.Episode;
        frame = 0;
        phase = 0;
        phaseStartTime = 0f;
        escapeSequenceSince = -1f;
        wobbleStart = 0f;
        pickupsDone = 0;
        nextViewPlaceTime = 0f;
        fleeDirection = Vector3.zero;
        writer?.WriteLine($"EPISODE {e.Episode}");
    }

    // "default": chase, catch, stun, hits, death. (Since D34 step M2 the Stalker is active from the start;
    //            the opening look-at and look-away phases remain but no longer wake it.)
    // "lose":    detection, then the player is moved out of sight and hearing range.
    // "contact": like default but the player keeps the real controller, standing still; catch, then hits.
    // "blind":   like contact, but after waking the flashlight stays on the Stalker's middle; only once it is within 3 m, aimed with a human-like wobble; checks the close stun (D38).
    // "noise":   approach the Stalker from behind crouching, stand still, then walk; checks hearing (D22).
    // "stalk":   stand 45 m in front of it, look at it briefly, then look away; checks Passive mode (D34).
    // "strafe":  walk sideways in front of it, switching every 1.5 s; checks the aimed attack (D36).
    // "endgame": stand still 150 m behind it; three candles are picked up 8 s apart; checks the pings and the endgame hunt (D39).
    // "flee":    stand 45 m in front of it while it stalks, then sprint away; checks tracking.
    // "fly":     debug flight (double-tap Jump): rise, fly forward, stop, fall (Editor and development builds).
    // "battery": flashlight on until the battery runs out, a refused switch-on, then a switch-on after recharging.
    // "input":   the real player controller driven through ScriptedInputSource (no Stalker involvement);
    //            traces the player instead of the Stalker.
    // "reset":   stage 5b: the default script as three episodes with the same seed, reset in place between them.
    string scenario = "default";
    ScriptedInputSource scripted;
    FlashlightController flashlightController;

    void Start()
    {
        stalker = FindAnyObjectByType<StalkerMove>();
        player = FindAnyObjectByType<PlayerMovement>();
        playerCam = FindAnyObjectByType<PlayerCam>();
        playerHealth = FindAnyObjectByType<PlayerHealth>();
        if (stalker == null || player == null)
        {
            Debug.LogError("[StalkerTrace] Stalker or player not found.");
            Application.Quit(2);
            return;
        }
        agent = stalker.GetComponent<NavMeshAgent>();
        animator = stalker.animator;
        flashlight = stalker.flashlightSpotlight;
        playerBody = player.GetComponent<Rigidbody>();
        stalkerStart = stalker.transform.position;

        if (scenario == "input" || scenario == "battery" || scenario == "fly")
        {
            scripted = new ScriptedInputSource("bot:harness");
            player.InputRouter.SetSource(scripted);
        }
        if (scenario == "keys")
        {
            // Virtual devices; a headless player has none, and is not "focused".
            UnityEngine.InputSystem.InputSystem.settings.backgroundBehavior =
                UnityEngine.InputSystem.InputSettings.BackgroundBehavior.IgnoreFocus;
            virtualKeyboard = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>("HarnessKeyboard");
            virtualMouse = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>("HarnessMouse");
        }
        if (scenario == "input" || scenario == "keys" || scenario == "battery" || scenario == "fly")
            flashlightController = FindAnyObjectByType<FlashlightController>();

        writer = new StreamWriter(outputPath, false, new UTF8Encoding(false));
        StalkerMove.SignalRaised += OnSignal;
        if (resetCheck)
        {
            EpisodeManager.EpisodeStarted += OnEpisodeStarted;
            EpisodeManager.EpisodeEnded += OnEpisodeEnded;
            writer.WriteLine("EPISODE 1");
        }
        Debug.Log($"[StalkerTrace] Writing {outputPath}");
    }

    void OnDestroy()
    {
        StalkerMove.SignalRaised -= OnSignal;
        EpisodeManager.EpisodeStarted -= OnEpisodeStarted;
        EpisodeManager.EpisodeEnded -= OnEpisodeEnded;
        writer?.Dispose();
    }

    void OnSignal(StalkerMove s, StalkerSignal signal)
    {
        writer?.WriteLine($"SIGNAL f={frame} {signal}");
    }

    void Update()
    {
        if (writer == null) return;
        if (resetCheck && !episodeEnding && frame >= ResetEpisodeFrames && EpisodeManager.Instance != null)
        {
            EpisodeManager.Instance.EndEpisode("requested");
            return;
        }
        RunScript();
    }

    // The scripted player. Positions are relative to the Stalker's start, so the script does not depend
    // on where the player spawns. Every step depends only on game time and game state.
    void RunScript()
    {
        if (scenario == "input" || scenario == "keys")
        {
            RunInputScript();
            return;
        }
        if (scenario == "fly")
        {
            // Debug flight: double-tap Jump, rise, fly forward, double-tap again, fall back under gravity.
            if (frame == 0) Place(player.transform.position); // stand on the ground surface above the spawn
            scripted.Move = Vector2.zero;
            scripted.Jump = frame == 10 || frame == 14 || (frame >= 30 && frame < 80) || frame == 200 || frame == 204;
            if (frame >= 90 && frame < 190) scripted.Move = new Vector2(0f, 1f);
            return;
        }
        if (scenario == "battery")
        {
            // Presses go through the input layer, so the real FlashlightController applies the battery rules.
            if (frame == 50) scripted.PressFlashlight();    // t = 1 s: on, battery runs out after about 30 s
            if (frame == 1650) scripted.PressFlashlight();  // t = 33 s: empty, so the switch-on is refused
            if (frame == 2000) scripted.PressFlashlight();  // t = 40 s: about 27 %, switches on
            return;
        }

        var gm = GameManager.Instance;
        GameState gs = gm != null ? gm.currentState : GameState.Exploration;
        bool inCapture = gs == GameState.Caught || gs == GameState.Dragging || gs == GameState.Blackout || gs == GameState.GettingUp;

        Vector3 away = (Vector3.zero - stalkerStart);
        away.y = 0f;
        away = away.sqrMagnitude > 0.01f ? away.normalized : Vector3.forward;

        if (scenario == "noise")
        {
            // Hearing check (D22): the player starts 30 m behind the Stalker (its blind side), follows it
            // crouching (crouch steps carry 5 m: not heard), then stands still (silent), then sprints (sprint
            // steps carry 52.5 m since D35: heard). (Walking, 22.5 m, does not close the gap on a patrol at 7 m/s.) Since the Stalker patrols from the start
            // (D34 M2) the player is placed behind where it is at the start, once (every placement is a landing,
            // and landings are loud).
            if (phase == 0)
            {
                scripted = new ScriptedInputSource("bot:harness");
                player.InputRouter.SetSource(scripted);
                Vector3 back = -stalker.transform.forward;
                back.y = 0f;
                back = back.sqrMagnitude > 0.01f ? back.normalized : away;
                Place(stalker.transform.position + back * 30f);
                phase = 1;
            }
            if (inCapture) { scripted.Move = Vector2.zero; return; }
            Aim(stalker.transform.position + Vector3.up * 2f);

            float t = EpisodeClock.Now;
            scripted.Move = Vector2.zero;
            scripted.Crouch = false;
            scripted.Sprint = false;
            if (t >= 1f && t < 10f) scripted.Crouch = true;   // stays crouched while stopping, so no walk step slips out
            if (t >= 1f && t < 8f) scripted.Move = new Vector2(0f, 1f);
            if (t >= 10f && t < 20f) { scripted.Move = new Vector2(0f, 1f); scripted.Sprint = true; }
            return;
        }

        if (scenario == "endgame")
        {
            // Candle pings and the endgame (D39): the player stands still 150 m from the Stalker towards the middle
            // of the map, out of sight; the harness picks up the run's three candles at 4 s, 12 s and 20 s (not placing them).
            if (phase == 0)
            {
                scripted = new ScriptedInputSource("bot:harness");
                player.InputRouter.SetSource(scripted);
                Vector3 toMiddle = new Vector3(230f, 0f, -200f) - stalker.transform.position; toMiddle.y = 0f;
                Place(stalker.transform.position + toMiddle.normalized * 150f);
                phase = 1;
            }
            scripted.Move = Vector2.zero;
            scripted.Sprint = false;
            var site = RitualSite.Current;
            if (site != null && !inCapture && pickupsDone < 3 && EpisodeClock.Now >= 4f + 8f * pickupsDone)
            {
                var candles = new List<RitualCandle>(FindObjectsByType<RitualCandle>(FindObjectsSortMode.None));
                candles.Sort((x, y) => string.CompareOrdinal(x.Id, y.Id));
                foreach (var c in candles)
                {
                    if (!c.CanInteract) continue;
                    c.gameObject.SetActive(false);
                    site.PickUp(c, player.transform.position);
                    break;
                }
                pickupsDone++;
            }
            return;
        }

        if (scenario == "flee")
        {
            // Tracking (D34 M3 follow-up): the player stands 45 m in front of the Stalker (it starts stalking),
            // then at 6 s turns and sprints straight away from it for 6 s, then walks on.
            if (phase == 0)
            {
                scripted = new ScriptedInputSource("bot:harness");
                player.InputRouter.SetSource(scripted);
                Vector3 fwd = stalker.transform.forward; fwd.y = 0f;
                fwd = fwd.sqrMagnitude > 0.01f ? fwd.normalized : away;
                Place(stalker.transform.position + fwd * 45f);
                fleeDirection = fwd;
                phase = 1;
            }
            if (inCapture) { scripted.Move = Vector2.zero; scripted.Sprint = false; return; }
            float ft = EpisodeClock.Now;
            if (ft < 6f) { Aim(stalker.transform.position + Vector3.up * 2f); scripted.Move = Vector2.zero; scripted.Sprint = false; }
            else
            {
                Aim(playerCam.transform.position + fleeDirection * 20f);
                scripted.Move = new Vector2(0f, 1f);
                scripted.Sprint = ft < 12f;
            }
            return;
        }

        if (scenario == "strafe")
        {
            // Aimed attacks (D36): the player keeps the real controller and walks sideways (never
            // sprinting), switching direction every 1.5 s, facing the Stalker; it should still land hits.
            if (phase == 0)
            {
                scripted = new ScriptedInputSource("bot:harness");
                player.InputRouter.SetSource(scripted);
                Vector3 fwd = stalker.transform.forward; fwd.y = 0f;
                fwd = fwd.sqrMagnitude > 0.01f ? fwd.normalized : away;
                Place(stalker.transform.position + fwd * 15f);
                phase = 1;
            }
            if (inCapture) { scripted.Move = Vector2.zero; return; }
            if (gs == GameState.EscapeSequence && phase == 1)
            {
                if (escapeSequenceSince < 0f) escapeSequenceSince = EpisodeClock.Now;
                if (EpisodeClock.Now - escapeSequenceSince > 2f) { phase = 2; nextViewPlaceTime = 0f; }
            }
            if (phase == 2) StepIntoView();
            Aim(stalker.transform.position + Vector3.up * 2f);
            scripted.Move = new Vector2(Mathf.FloorToInt(EpisodeClock.Now / 1.5f) % 2 == 0 ? 1f : -1f, 0f);
            return;
        }

        if (scenario == "stalk")
        {
            // Passive mode (D34): the player stands 45 m in front of the Stalker (seen, but farther than
            // huntRange, so it stalks), looks away, looks at it from 8 s to 10 s (it should withdraw), then
            // looks away and stands still until it strikes (patience, or the player is in the open).
            if (phase == 0)
            {
                scripted = new ScriptedInputSource("bot:harness");
                player.InputRouter.SetSource(scripted);
                Vector3 fwd = stalker.transform.forward; fwd.y = 0f;
                fwd = fwd.sqrMagnitude > 0.01f ? fwd.normalized : away;
                Place(stalker.transform.position + fwd * 45f);
                phase = 1;
            }
            Vector3 toStalker = stalker.transform.position - playerCam.transform.position; toStalker.y = 0f;
            bool lookAt = EpisodeClock.Now >= 8f && EpisodeClock.Now < 10f;
            Aim(lookAt ? stalker.transform.position + Vector3.up * 2f : playerCam.transform.position - toStalker.normalized * 10f);
            return;
        }

        if (scenario == "contact" || scenario == "blind")
        {
            // The player keeps the real controller (standing still through ScriptedInputSource) and lets
            // the Stalker come to them: first catch, then, after waking, hits until death.
            switch (phase)
            {
                case 0:
                    scripted = new ScriptedInputSource("bot:harness");
                    player.InputRouter.SetSource(scripted);
                    Place(stalkerStart + away * 25f);
                    phase = 1;
                    break;
                case 1:
                    if (gm != null && !gm.hasBeenCaught) StepIntoView();
                    if (gs == GameState.EscapeSequence)
                    {
                        if (escapeSequenceSince < 0f) escapeSequenceSince = EpisodeClock.Now;
                        if (EpisodeClock.Now - escapeSequenceSince > 2f)
                        {
                            Vector3 dir = player.transform.position - stalker.transform.position;
                            dir.y = 0f;
                            dir = dir.sqrMagnitude > 0.01f ? dir.normalized : away;
                            Place(stalker.transform.position + dir * 25f);
                            phase = 2;
                        }
                    }
                    break;
                case 2:
                    if (!inCapture) StepIntoView();
                    if (scenario == "blind" && !inCapture)
                    {
                        // After waking: once it is already on the player (within 3 m), light on and kept on its middle.
                        Vector3 gap = stalker.transform.position - player.transform.position; gap.y = 0f;
                        if (flashlight != null && gap.magnitude < 3f) flashlight.enabled = true;
                        if (flashlight != null && flashlight.enabled)
                        {
                            // Aim like a person under attack: on its middle, wobbling +-35 degrees sideways and
                            // +-15 degrees up and down (the owner's run log, 2026-11-27, showed 5 to 30 degrees off sideways).
                            Vector3 to = stalker.transform.position + Vector3.up * (stalker.EyeHeightWorld * 0.55f) - playerCam.transform.position;
                            float wt = EpisodeClock.Now - wobbleStart;
                            Quaternion wobble = Quaternion.Euler(15f * Mathf.Sin(wt * 2f * Mathf.PI / 0.9f), 35f * Mathf.Sin(wt * 2f * Mathf.PI / 1.3f), 0f);
                            if (to.sqrMagnitude > 0.01f) playerCam.SetRotation(Quaternion.LookRotation(to) * wobble);
                        }
                        else wobbleStart = EpisodeClock.Now;
                    }
                    break;
            }
            return;
        }

        // The harness moves the player itself; the controller would only fight it.
        if (!inCapture && player.enabled) player.enabled = false;

        if (scenario == "lose")
        {
            switch (phase)
            {
                case 0: // inside proximity activation and hearing range
                    Place(stalkerStart + away * 25f);
                    phase = 1;
                    break;
                case 1: // as soon as the chase starts, get far out of sight (60 m) and hearing (50 m) range
                    StepIntoView();
                    if (stalker.IsChasing)
                    {
                        Place(stalkerStart + away * 150f);
                        phase = 2;
                    }
                    break;
            }
            return;
        }

        switch (phase)
        {
            case 0: // stand 40 m away (outside proximity activation), looking at the Stalker
                Place(stalkerStart + away * 40f);
                phase = 1; phaseStartTime = EpisodeClock.Now;
                break;

            case 1: // keep looking for 0.6 s, so the Stalker counts as "seen"
                Aim(stalker.transform.position + Vector3.up * stalker.EyeHeightWorld);
                if (EpisodeClock.Now - phaseStartTime > 0.6f) { phase = 2; phaseStartTime = EpisodeClock.Now; }
                break;

            case 2: // look away, then step into the Stalker's view; the chase and the capture follow on their own
                Aim(playerCam.transform.position + away * 10f);
                if (gm != null && gm.hasBeenCaught) phase = 3;
                else if (stalker.activated) StepIntoView();
                else if (!stalker.activated && EpisodeClock.Now - phaseStartTime > 1.5f)
                {
                    // Sight activation did not happen (line of sight can be blocked by terrain):
                    // step inside the proximity-activation radius instead.
                    Place(stalkerStart + away * 25f);
                    phase = 6;
                }
                break;

            case 6: // proximity activation path; continue as in phase 2
                if (gm != null && gm.hasBeenCaught) phase = 3;
                else StepIntoView();
                break;

            case 5: // after the stun: be found again for the hits
                if (!inCapture) StepIntoView();
                break;

            case 3: // wait for the capture sequence to finish
                if (gs == GameState.EscapeSequence)
                {
                    if (escapeSequenceSince < 0f) escapeSequenceSince = EpisodeClock.Now;
                    if (EpisodeClock.Now - escapeSequenceSince > 2f)
                    {
                        // Stand 22 m from the Stalker with the flashlight on its eyes.
                        Vector3 dir = player.transform.position - stalker.transform.position;
                        dir.y = 0f;
                        dir = dir.sqrMagnitude > 0.01f ? dir.normalized : away;
                        Place(stalker.transform.position + dir * 22f);
                        if (flashlight != null) flashlight.enabled = true;
                        phase = 4; phaseStartTime = EpisodeClock.Now;
                    }
                }
                break;

            case 4: // keep the beam on the Stalker for 6 s, then switch it off and stand still
                Aim(stalker.transform.position + Vector3.up * stalker.EyeHeightWorld);
                if (EpisodeClock.Now - phaseStartTime > 6f)
                {
                    if (flashlight != null) flashlight.enabled = false;
                    phase = 5;
                }
                break;
        }
    }

    // Drives the real PlayerMovement, PlayerCam and FlashlightController through the input layer only,
    // the way the Player AI will. Timeline in game seconds.
    struct InputStep
    {
        public Vector2 Move;
        public bool Sprint, Crouch, Jump, Flashlight;
        public Vector2 LookDegrees;
    }

    // The scripted timeline (game seconds), shared by the "input" and "keys" scenarios.
    InputStep InputTimeline()
    {
        float t = EpisodeClock.Now;
        var s = new InputStep();
        if (t >= 0.5f && t < 3.5f) s.Move = new Vector2(0f, 1f);                            // walk
        if (t >= 3.5f && t < 8.5f) { s.Move = new Vector2(0f, 1f); s.Sprint = true; }        // sprint until stamina runs out
        if (t >= 8.5f && t < 10.5f) { s.Move = new Vector2(0f, 1f); s.Crouch = true; }       // crouch-walk
        if (t >= 11.0f && t < 11.1f) s.Jump = true;                                         // jump
        if (frame == 600 || frame == 850) s.Flashlight = true;                              // flashlight on, later off
        if (t >= 12.0f && t < 13.5f) s.LookDegrees.x = 60f * Time.deltaTime;                // turn 90 degrees right
        if (t >= 13.5f && t < 16.0f) s.Move = new Vector2(1f, 0f);                          // strafe right
        if (t >= 14.0f && t < 14.5f) s.LookDegrees.y = 20f * Time.deltaTime;                // look up 10 degrees
        return s;
    }

    // "input": through ScriptedInputSource. "keys": through virtual keyboard and mouse devices and the
    // human KeyboardMouseInputSource, i.e. the full Input System path a person uses.
    void RunInputScript()
    {
        InputStep s = InputTimeline();

        if (scenario == "input")
        {
            scripted.Move = s.Move;
            scripted.Sprint = s.Sprint;
            scripted.Crouch = s.Crouch;
            scripted.Jump = s.Jump;
            if (s.Flashlight) scripted.PressFlashlight();
            if (s.LookDegrees != Vector2.zero) scripted.AddLook(s.LookDegrees);
            return;
        }

        var keys = new System.Collections.Generic.List<UnityEngine.InputSystem.Key>();
        if (s.Move.y > 0f) keys.Add(UnityEngine.InputSystem.Key.W);
        if (s.Move.y < 0f) keys.Add(UnityEngine.InputSystem.Key.S);
        if (s.Move.x > 0f) keys.Add(UnityEngine.InputSystem.Key.D);
        if (s.Move.x < 0f) keys.Add(UnityEngine.InputSystem.Key.A);
        if (s.Sprint) keys.Add(UnityEngine.InputSystem.Key.LeftShift);
        if (s.Crouch) keys.Add(UnityEngine.InputSystem.Key.LeftCtrl);
        if (s.Jump) keys.Add(UnityEngine.InputSystem.Key.Space);
        if (s.Flashlight) keys.Add(UnityEngine.InputSystem.Key.F);
        UnityEngine.InputSystem.InputSystem.QueueStateEvent(virtualKeyboard,
            new UnityEngine.InputSystem.LowLevel.KeyboardState(keys.ToArray()));

        // Convert the wanted turn back into mouse movement with the human source's own formula.
        if (s.LookDegrees != Vector2.zero)
        {
            var gs = GameSettings.Instance;
            float k = KeyboardMouseInputSource.LegacyMouseAxisScale * Time.deltaTime;
            Vector2 delta = new Vector2(s.LookDegrees.x / (k * gs.mouseSensitivityX), s.LookDegrees.y / (k * gs.mouseSensitivityY));
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(virtualMouse,
                new UnityEngine.InputSystem.LowLevel.MouseState { delta = delta });
        }
    }

    UnityEngine.InputSystem.Keyboard virtualKeyboard;
    UnityEngine.InputSystem.Mouse virtualMouse;

    // Since the zone patrol (stage 4g, D27) the Stalker no longer walks towards the player, so the scripted
    // player steps into its view instead: 18 m in front of it, again every 2 s until it starts chasing.
    float nextViewPlaceTime;
    Vector3 fleeDirection;
    void StepIntoView()
    {
        if (!stalker.activated || stalker.IsChasing || stalker.IsStunned || EpisodeClock.Now < nextViewPlaceTime) return;
        Vector3 forward = stalker.transform.forward;
        forward.y = 0f;
        forward = forward.sqrMagnitude > 0.01f ? forward.normalized : Vector3.forward;
        Place(stalker.transform.position + forward * 18f);
        nextViewPlaceTime = EpisodeClock.Now + 2f;
    }

    void Place(Vector3 pos)
    {
        if (Physics.Raycast(pos + Vector3.up * 200f, Vector3.down, out RaycastHit hit, 400f))
            pos.y = hit.point.y + 1f;
        if (playerBody != null)
        {
            playerBody.position = pos;
            playerBody.linearVelocity = Vector3.zero;
        }
        player.transform.position = pos;
    }

    void Aim(Vector3 worldPoint)
    {
        if (playerCam == null) return;
        Vector3 dir = worldPoint - playerCam.transform.position;
        if (dir.sqrMagnitude < 0.0001f) return;
        playerCam.SetRotation(Quaternion.LookRotation(dir));
    }

    void LateUpdate()
    {
        if (writer == null) return;

        var gm = GameManager.Instance;
        sb.Clear();

        if (scenario == "input" || scenario == "keys" || scenario == "battery" || scenario == "fly")
        {
            sb.Append("f=").Append(frame);
            sb.Append(" t=").Append(F(EpisodeClock.Now, 2));
            sb.Append(" p=").Append(V(player.transform.position));
            if (playerBody != null) sb.Append(" v=").Append(V(playerBody.linearVelocity));
            sb.Append(" stam=").Append(F(player.currentStamina, 3));
            sb.Append(" crouch=").Append(B(player.IsCrouching));
            sb.Append(" sprint=").Append(B(player.IsSprinting));
            sb.Append(" noise=").Append(F(player.NoiseLevel, 3));
            sb.Append(" fly=").Append(B(player.IsFlying));
            if (flashlightController != null)
                sb.Append(" light=").Append(B(flashlightController.IsOn))
                  .Append(" bat=").Append(F(flashlightController.BatteryPercent, 3));
            if (playerCam != null) sb.Append(" cam=").Append(V(playerCam.transform.eulerAngles));
            if (player.orientation != null) sb.Append(" ori=").Append(F(player.orientation.eulerAngles.y, 3));
            if (gm != null) sb.Append(" gs=").Append(gm.currentState);
            WriteLineAndAdvance(scenario == "battery" ? 2250 : scenario == "fly" ? 400 : 1000);
            return;
        }

        sb.Append("f=").Append(frame);
        sb.Append(" t=").Append(F(EpisodeClock.Now, 2));
        sb.Append(" ph=").Append(phase);
        sb.Append(" pos=").Append(V(stalker.transform.position));
        sb.Append(" yaw=").Append(F(stalker.transform.eulerAngles.y, 3));
        sb.Append(" mode=").Append(stalker.ModeName);
        var percept = stalker.LastPercept;
        sb.Append(" see=").Append(B(percept.CanSee)).Append(" hear=").Append(B(percept.CanHear));
        sb.Append(" act=").Append(B(stalker.activated));
        sb.Append(" ch=").Append(B(stalker.IsChasing));
        sb.Append(" se=").Append(B(stalker.IsSearching));
        sb.Append(" st=").Append(B(stalker.IsStunned));
        sb.Append(" at=").Append(B(stalker.IsAttacking));
        sb.Append(" kill=").Append(B(stalker.killOnAttack));
        if (agent != null)
        {
            sb.Append(" ag=").Append(B(agent.isStopped)).Append(B(agent.hasPath)).Append(B(agent.pathPending));
            sb.Append(" spd=").Append(F(agent.speed, 3));
            sb.Append(" dest=").Append(V(agent.destination));
            sb.Append(" vel=").Append(V(agent.velocity));
        }
        if (animator != null)
        {
            sb.Append(" anim=")
              .Append(B(animator.GetBool(stalker.walkParamName)))
              .Append(B(animator.GetBool(stalker.runParamName)))
              .Append(B(animator.GetBool(stalker.attackBoolName)))
              .Append(B(animator.GetBool(stalker.triggeredBoolName)))
              .Append(B(animator.GetBool("isStunned")));
        }
        if (gm != null) sb.Append(" gs=").Append(gm.currentState).Append(" caught=").Append(B(gm.hasBeenCaught));
        if (playerHealth != null) sb.Append(" hp=").Append(playerHealth.CurrentHealth);
        sb.Append(" p=").Append(V(player.transform.position));
        sb.Append(" light=").Append(B(flashlight != null && flashlight.enabled));
        if (scenario == "blind" && flashlight != null)
        {
            // Beam angle to the Stalker's middle and head (degrees), for the close-stun check.
            Vector3 o = flashlight.transform.position;
            Vector3 mid = stalker.transform.position + Vector3.up * (stalker.EyeHeightWorld * 0.55f);
            Vector3 head = stalker.transform.position + Vector3.up * stalker.EyeHeightWorld;
            sb.Append(" bmid=").Append(F(Vector3.Angle(flashlight.transform.forward, mid - o), 1));
            sb.Append(" bhead=").Append(F(Vector3.Angle(flashlight.transform.forward, head - o), 1));
            sb.Append(" spot=").Append(F(flashlight.spotAngle, 1));
        }
        if (resetCheck)
        {
            // Full precision for the reset check (stage 5b): the clock, the player and the camera.
            sb.Append(" now=").Append(EpisodeClock.Now.ToString("R", CultureInfo.InvariantCulture));
            Vector3 pp = player.transform.position;
            sb.Append(" pr=").Append(pp.x.ToString("R", CultureInfo.InvariantCulture)).Append(',')
              .Append(pp.y.ToString("R", CultureInfo.InvariantCulture)).Append(',').Append(pp.z.ToString("R", CultureInfo.InvariantCulture));
            if (playerCam != null)
            {
                Vector3 cp = playerCam.transform.position;
                Quaternion cr = playerCam.transform.rotation;
                sb.Append(" cr=").Append(cp.x.ToString("R", CultureInfo.InvariantCulture)).Append(',')
                  .Append(cp.y.ToString("R", CultureInfo.InvariantCulture)).Append(',').Append(cp.z.ToString("R", CultureInfo.InvariantCulture))
                  .Append(',').Append(cr.y.ToString("R", CultureInfo.InvariantCulture));
            }
        }
        WriteLineAndAdvance(TotalFrames);
    }

    void WriteLineAndAdvance(int totalFrames)
    {
        writer.WriteLine(sb.ToString());

        frame++;
        if (resetCheck)   // episodes end through the EpisodeManager
        {
            if (finishAfterThisFrame) FinishTrace();
            return;
        }
        if (frame >= totalFrames) FinishTrace();
    }

    void FinishTrace()
    {
        if (writer == null) return;
        writer.WriteLine("END");
        writer.Flush();
        writer.Dispose();
        writer = null;
        Debug.Log("[StalkerTrace] Finished.");
        Application.Quit(0);
    }

    static string B(bool b) => b ? "1" : "0";
    static string F(float v, int digits) => v.ToString("F" + digits, CultureInfo.InvariantCulture);
    static string V(Vector3 v) => $"({F(v.x, 4)},{F(v.y, 4)},{F(v.z, 4)})";
}
