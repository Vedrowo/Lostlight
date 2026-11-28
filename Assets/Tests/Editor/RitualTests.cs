using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

// Roadmap stage 4f: the ritual (D15, D32).
public class RitualTests
{
    readonly List<GameObject> created = new List<GameObject>();

    GameObject Make(string name)
    {
        var go = new GameObject(name);
        created.Add(go);
        return go;
    }

    [TearDown]
    public void TearDown()
    {
        foreach (var go in created) if (go != null) Object.DestroyImmediate(go);
        created.Clear();
        if (GameManager.Instance != null && GameManager.Instance.name == "TestGameManager") GameManager.Instance = null;
    }

    [Test]
    public void PickActive_IsReproducibleDistinctAndSized()
    {
        for (int seed = 0; seed < 200; seed++)
        {
            int[] a = RitualSite.PickActive(6, 3, seed);
            CollectionAssert.AreEqual(a, RitualSite.PickActive(6, 3, seed), $"seed {seed}");
            Assert.AreEqual(3, a.Length);
            Assert.AreEqual(3, a.Distinct().Count());
            Assert.IsTrue(a.All(i => i >= 0 && i < 6));
        }
        Assert.AreEqual(4, RitualSite.PickActive(4, 9, 1).Length, "never more than there are");
        Assert.AreEqual(0, RitualSite.PickActive(0, 3, 1).Length);
    }

    [Test]
    public void PickActive_UsesEverySpotOverManySeeds()
    {
        var counts = new int[6];
        for (int seed = 0; seed < 600; seed++)
            foreach (int i in RitualSite.PickActive(6, 3, seed)) counts[i]++;
        foreach (int c in counts) Assert.That(c, Is.InRange(200, 400), "each spot is picked about half the time");
    }

    [Test]
    public void Candles_ArePickedUpAndPlacedOnSlotsInOrder()
    {
        var site = Make("Circle").AddComponent<RitualSite>();
        site.placeNoise = 0f;
        site.candleSlots = new Transform[3];
        for (int i = 0; i < 3; i++)
        {
            var slot = Make("Slot" + i).transform;
            slot.position = new Vector3(i * 2f, 0f, 0f);
            site.candleSlots[i] = slot;
        }

        var candles = new RitualCandle[2];
        for (int i = 0; i < 2; i++)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder); // 1 x 2 x 1 m, centred
            created.Add(go);
            go.transform.position = new Vector3(50f + i * 10f, 5f, 0f);
            candles[i] = go.AddComponent<RitualCandle>();
            candles[i].candleId = "c" + i;
            candles[i].Bind(site);
        }

        Assert.IsFalse(site.CanInteract, "nothing to place yet");
        candles[0].Interact(null);
        Assert.AreEqual(1, site.CarriedCount);
        Assert.IsFalse(candles[0].gameObject.activeSelf, "a carried candle is hidden");
        Assert.IsFalse(candles[0].CanInteract, "cannot be picked up twice");
        candles[1].Interact(null);
        Assert.AreEqual(2, site.CarriedCount);
        Assert.IsTrue(site.CanInteract);

        site.Interact(null);
        Assert.AreEqual(1, site.PlacedCount);
        Assert.AreEqual(1, site.CarriedCount);
        Assert.IsTrue(candles[0].gameObject.activeSelf && candles[0].IsPlaced);
        Assert.IsTrue(candles[0].TryGetBounds(out Bounds b));
        Assert.AreEqual(0f, b.min.y, 1e-3f, "the candle stands on the slot");
        Assert.AreEqual(0f, b.center.x, 1e-3f);

        site.Interact(null);
        Assert.AreEqual(2, site.PlacedCount);
        Assert.AreEqual(2f, candles[1].transform.position.x, 1e-3f, "second candle on the second slot");
        Assert.IsFalse(site.CanInteract, "nothing left to place");
        Assert.IsFalse(site.Started, "one slot is still free");
    }

    [Test]
    public void Circle_CanBeAimedAtAnywhereInsideIt()
    {
        // A 4 m wide, flat disc at the origin with its collider, standing in for the circle.
        var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        created.Add(disc);
        disc.transform.localScale = new Vector3(4f, 0.05f, 4f);
        var site = disc.AddComponent<RitualSite>();
        site.edgeReach = 2.5f;
        site.aimReach = 7f;
        Physics.SyncTransforms();

        Vector3 cam = new Vector3(3.5f, 1.7f, 0f);
        Vector3 body = new Vector3(3.5f, 1f, 0f);
        Assert.IsTrue(site.IsInReach(body, cam, (new Vector3(-1.5f, 0f, 0f) - cam).normalized, out float angle), "far side of the circle");
        Assert.AreEqual(0f, angle);
        Assert.IsTrue(site.IsInReach(body, cam, (new Vector3(1.8f, 0f, 0.5f) - cam).normalized, out _), "near edge");
        Assert.IsFalse(site.IsInReach(body, cam, (new Vector3(3f, 0f, 4f) - cam).normalized, out _), "looking past the circle");
        Assert.IsFalse(site.IsInReach(body, cam, Vector3.up, out _), "looking up");
        Vector3 farCam = new Vector3(6f, 1.7f, 0f);
        Assert.IsFalse(site.IsInReach(new Vector3(6f, 1f, 0f), farCam, (Vector3.zero - farCam).normalized, out _), "standing too far from the edge");
    }

    [Test]
    public void Exorcise_StopsTheStalkerAndSetsTheGameState()
    {
        if (Object.FindAnyObjectByType<SunlightControl>() != null || Object.FindAnyObjectByType<AudioManager>() != null)
            Assert.Ignore("Run these tests with an empty scene open; SetState would modify scene objects.");

        var gm = Make("TestGameManager").AddComponent<GameManager>();
        GameManager.Instance = gm;
        var onEnable = typeof(GameManager).GetMethod("OnEnable", BindingFlags.Instance | BindingFlags.NonPublic);
        var onDisable = typeof(GameManager).GetMethod("OnDisable", BindingFlags.Instance | BindingFlags.NonPublic);
        onEnable.Invoke(gm, null);
        try
        {
            var stalker = Make("TestStalker").AddComponent<StalkerMove>();
            gm.currentState = GameState.Chased;
            stalker.Exorcise();
            Assert.IsTrue(stalker.IsExorcised);
            Assert.AreEqual("exorcised", stalker.ModeName);
            Assert.IsFalse(stalker.IsChasing);
            Assert.IsFalse(stalker.killOnAttack);
            Assert.AreEqual(GameState.StalkerExorcised, gm.currentState);

            gm.currentState = GameState.Exploration;
            stalker.Exorcise();
            Assert.AreEqual(GameState.Exploration, gm.currentState, "the signal is raised only once");
        }
        finally { onDisable.Invoke(gm, null); }
    }

    [Test]
    public void Pickups_PingLouderAndCloser_AndTheFinalOneStartsTheEndgame()
    {
        // D39: each pickup is a noise near the player; the final pickup starts the Stalker's endgame hunt.
        var stalker = Make("TestStalker").AddComponent<StalkerMove>();
        var site = Make("Circle").AddComponent<RitualSite>();
        site.placeNoise = 0f;
        site.candleSlots = new Transform[3];
        for (int i = 0; i < 3; i++) site.candleSlots[i] = Make("Slot" + i).transform;

        var heard = new List<NoiseEvent>();
        System.Action<NoiseEvent> listen = e => heard.Add(e);
        NoiseSystem.Emitted += listen;
        try
        {
            for (int i = 0; i < 3; i++)
            {
                var go = Make("Candle" + i);
                go.transform.position = new Vector3(100f * i, 0f, 0f);
                var candle = go.AddComponent<RitualCandle>();
                candle.candleId = "c" + i;
                candle.Bind(site);
                Assert.IsFalse(stalker.InRitualEndgame, "no endgame before the final candle");
                candle.Interact(null);

                Assert.AreEqual(i + 1, heard.Count, "one noise per pickup");
                NoiseEvent e = heard[i];
                Assert.AreEqual("candle_ping", e.Kind);
                Assert.AreEqual(NoiseSource.Player, e.Source);
                Assert.IsTrue(e.IgnoresCover, "a ritual sound is not halved by cover");
                Assert.AreEqual(site.pickupPingRadius[i], e.Radius, 1e-3f, "louder with each candle");
                Vector3 off = e.Position - go.transform.position; off.y = 0f;
                Assert.LessOrEqual(off.magnitude, site.pickupPingOffset[i] + 1e-3f, "only roughly where the player is");
            }
            Assert.IsTrue(site.Endgame, "the final pickup starts the endgame");
            Assert.IsTrue(stalker.InRitualEndgame, "and tells the Stalker");
            Assert.Greater(site.pickupPingRadius[2], site.pickupPingRadius[0]);
            Assert.Less(site.pickupPingOffset[2], site.pickupPingOffset[0]);
        }
        finally { NoiseSystem.Emitted -= listen; }
    }
}
