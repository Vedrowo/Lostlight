using System.Reflection;
using NUnit.Framework;
using UnityEngine;

// Roadmap stage 1: GameState changes moved from StalkerMove into GameManager.
// These tests replay random signal sequences through the real StalkerMove -> GameManager wiring
// and compare the result with a copy of the logic StalkerMove used before the move.
public class StalkerSignalStateTests
{
    GameObject gmObject;
    GameObject stalkerObject;
    GameManager gm;
    StalkerMove stalker;
    MethodInfo raiseSignal;

    [SetUp]
    public void SetUp()
    {
        if (Object.FindAnyObjectByType<SunlightControl>() != null || Object.FindAnyObjectByType<AudioManager>() != null)
            Assert.Ignore("Run these tests with an empty scene open; SetState would modify scene objects.");

        gmObject = new GameObject("TestGameManager");
        gm = gmObject.AddComponent<GameManager>();
        GameManager.Instance = gm;
        // Edit mode does not call OnEnable on plain MonoBehaviours, so subscribe the same way OnEnable does.
        typeof(GameManager).GetMethod("OnEnable", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(gm, null);

        stalkerObject = new GameObject("TestStalker");
        stalker = stalkerObject.AddComponent<StalkerMove>();
        raiseSignal = typeof(StalkerMove).GetMethod("RaiseSignal", BindingFlags.Instance | BindingFlags.NonPublic);
    }

    [TearDown]
    public void TearDown()
    {
        if (gm != null)
            typeof(GameManager).GetMethod("OnDisable", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(gm, null);
        if (GameManager.Instance == gm) GameManager.Instance = null;
        if (gmObject != null) Object.DestroyImmediate(gmObject);
        if (stalkerObject != null) Object.DestroyImmediate(stalkerObject);
    }

    // The pre-stage-1 behaviour, copied from StalkerMove (commit 15b4fda).
    class OldLogic
    {
        public GameState state = GameState.Exploration;
        public GameState previous; // default(GameState) == Exploration, as the old private field
        public bool caught;

        public void Apply(StalkerSignal signal)
        {
            // Since 2026-12-12 (owner's play-test): during the capture sequence chase and search signals are
            // ignored, and a catch makes the escape the state a later chase returns to.
            bool capture = state == GameState.Caught || state == GameState.Dragging || state == GameState.Blackout || state == GameState.GettingUp;
            if (capture && signal != StalkerSignal.Exorcised) return;
            switch (signal)
            {
                case StalkerSignal.PlayerDetected:
                    if (state != GameState.Chased) { previous = state; state = GameState.Chased; }
                    break;
                case StalkerSignal.ChaseLost:
                    if (state != GameState.Chased) state = previous;
                    break;
                case StalkerSignal.SearchEnded:
                case StalkerSignal.StunRecovered:
                    state = previous;
                    break;
                case StalkerSignal.PlayerCaught:
                    caught = true;
                    previous = GameState.EscapeSequence;
                    state = GameState.Caught;
                    break;
                case StalkerSignal.Exorcised:
                    // Not in the old code: added in stage 4f (D32).
                    state = GameState.StalkerExorcised;
                    break;
            }
        }
    }

    [Test]
    public void RandomSequences_MatchPreviousBehaviour()
    {
        var signals = (StalkerSignal[])System.Enum.GetValues(typeof(StalkerSignal));
        var states = (GameState[])System.Enum.GetValues(typeof(GameState));

        for (int seed = 0; seed < 50; seed++)
        {
            var rng = new System.Random(seed);
            var oldLogic = new OldLogic();
            gm.currentState = GameState.Exploration;
            gm.hasBeenCaught = false;
            typeof(GameManager).GetField("stalkerPreviousState", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(gm, default(GameState));

            for (int step = 0; step < 300; step++)
            {
                if (rng.NextDouble() < 0.25)
                {
                    // Other scripts (CaptureSequence, EscapeCar) also set the state.
                    var s = states[rng.Next(states.Length)];
                    oldLogic.state = s;
                    gm.SetState(s);
                }
                else
                {
                    var signal = signals[rng.Next(signals.Length)];
                    oldLogic.Apply(signal);
                    raiseSignal.Invoke(stalker, new object[] { signal });
                }

                Assert.AreEqual(oldLogic.state, gm.currentState, $"seed {seed}, step {step}: state differs");
                Assert.AreEqual(oldLogic.caught, gm.hasBeenCaught, $"seed {seed}, step {step}: hasBeenCaught differs");
            }
        }
    }

    [Test]
    public void ChaseLost_WhileChased_DoesNotRestore()
    {
        gm.currentState = GameState.Exploration;
        raiseSignal.Invoke(stalker, new object[] { StalkerSignal.PlayerDetected });
        Assert.AreEqual(GameState.Chased, gm.currentState);

        // Quirk preserved from the original code: losing the player while Chased keeps Chased.
        raiseSignal.Invoke(stalker, new object[] { StalkerSignal.ChaseLost });
        Assert.AreEqual(GameState.Chased, gm.currentState);

        raiseSignal.Invoke(stalker, new object[] { StalkerSignal.SearchEnded });
        Assert.AreEqual(GameState.Exploration, gm.currentState);
    }
}
