using NUnit.Framework;
using UnityEngine;

// Stage 6a (D47, reworked by D48): the player bot's light model, view cone and memory.
public class PlayerBotSenseTests
{
    [Test]
    public void Daylight_FarByDay_ShortAtNight_SmoothBetween()
    {
        Assert.AreEqual(BotSight.DayRange, BotSight.DaylightRange(40f), 1e-3f);
        Assert.AreEqual(BotSight.NightRange, BotSight.DaylightRange(-60f), 1e-3f);
        float previous = BotSight.DaylightRange(-60f);
        for (float e = -59f; e <= 40f; e += 1f)
        {
            float r = BotSight.DaylightRange(e);
            Assert.GreaterOrEqual(r, previous - 1e-4f, $"range falls as the sun rises at {e}");
            previous = r;
        }
        Assert.Less(BotSight.DaylightRange(-15f), BotSight.DayRange);      // 19:00, the blue hour
        Assert.Greater(BotSight.DaylightRange(-15f), BotSight.NightRange);
    }

    [Test]
    public void Beam_And_Lamps_ExtendTheRangeOnlyAtNight()
    {
        Assert.AreEqual(BotSight.BeamRange, BotSight.VisibleRange(-60f, true, false), 1e-3f);
        Assert.AreEqual(BotSight.LampLitRange, BotSight.VisibleRange(-60f, false, true), 1e-3f);
        Assert.AreEqual(BotSight.DayRange, BotSight.VisibleRange(40f, true, true), 1e-3f);   // daylight is farther anyway
    }

    [Test]
    public void LitLamps_SeenFartherAtNight()
    {
        Assert.AreEqual(BotSight.LampRange, BotSight.LampVisibleRange(60f), 1e-3f);
        Assert.AreEqual(BotSight.LampNightRange, BotSight.LampVisibleRange(-60f), 1e-3f);
        Assert.Greater(BotSight.LampNightRange, BotSight.LampRange);
    }

    [Test]
    public void ViewCone()
    {
        Vector3 eye = Vector3.zero;
        Assert.IsTrue(BotSight.InCone(eye, Vector3.forward, new Vector3(0f, 0f, 10f), 50f));
        Assert.IsTrue(BotSight.InCone(eye, Vector3.forward, new Vector3(5f, 0f, 10f), 50f));    // 27 degrees
        Assert.IsFalse(BotSight.InCone(eye, Vector3.forward, new Vector3(10f, 0f, 1f), 50f));   // 84 degrees
        Assert.IsFalse(BotSight.InCone(eye, Vector3.forward, new Vector3(0f, 0f, -10f), 50f));  // behind
        Assert.AreEqual(30f, BotSight.HorizontalHalfAngle(60f, 1f), 1e-3f);
        Assert.Greater(BotSight.HorizontalHalfAngle(60f, 16f / 9f), 30f);
    }

    [Test]
    public void Candles_KnownOnlyOnceSeen_ThenGoneOncePickedUp()
    {
        var m = new BotMemory();
        m.Reset(null);
        Assert.AreEqual(0, m.CandlesKnown(), "a first-time player knows no candles");
        Assert.IsTrue(m.SawCandle(2, new Vector3(5, 0, 5), 1f));
        Assert.IsFalse(m.SawCandle(2, new Vector3(5, 0, 5), 2f), "seen again: not news");
        Assert.AreEqual(1, m.CandlesKnown());
        Assert.IsTrue(m.CandleGone(2));
        Assert.IsFalse(m.CandleGone(2));
        Assert.AreEqual(0, m.CandlesKnown());
        Assert.IsFalse(m.CandleGone(7), "never seen: nothing to forget");
    }

    [Test]
    public void Lamps_Circle_Truck_RememberedOnceSeen()
    {
        var m = new BotMemory();
        m.Reset(null);
        Assert.IsFalse(m.RitualSeen || m.TruckSeen);
        Assert.IsTrue(m.SawLamp(0, new Vector3(0, 5, 0), 1f));
        Assert.IsFalse(m.SawLamp(0, new Vector3(0, 5, 0), 2f));
        Assert.IsFalse(m.ReachLamps(new Vector3(30, 0, 0), 10f));
        Assert.IsTrue(m.ReachLamps(new Vector3(5, 0, 0), 10f), "under it, height ignored");
        Assert.IsTrue(m.SawRitual(new Vector3(1, 0, 1), 3));
        Assert.AreEqual(3, m.RitualSlots);
        Assert.IsTrue(m.SawTruck(new Vector3(2, 0, 2)));
        Assert.IsFalse(m.SawTruck(new Vector3(2, 0, 2)));
    }

    [Test]
    public void Stalker_LastSensed_IsTheNewerOfSeenAndHeard()
    {
        var m = new BotMemory();
        m.Reset(null);
        Assert.IsFalse(m.LastStalkerPosition(0f, out _, out _));
        m.SetStalkerInView(true, new Vector3(1, 0, 0), 2f);
        m.SetStalkerInView(false, default, 3f);
        Assert.IsFalse(m.StalkerInView);
        m.HeardStalker(new Vector3(5, 0, 0), "footstep", 20f, 4f);
        Assert.IsTrue(m.LastStalkerPosition(6f, out Vector3 p, out float age));
        Assert.AreEqual(new Vector3(5, 0, 0), p);
        Assert.AreEqual(2f, age, 1e-4f);
        m.SetStalkerInView(true, new Vector3(9, 0, 0), 7f);
        m.LastStalkerPosition(7f, out p, out age);
        Assert.AreEqual(new Vector3(9, 0, 0), p);
        m.Reset(null);
        Assert.IsFalse(m.LastStalkerPosition(8f, out _, out _));
        Assert.AreEqual(0, m.Candles.Count);
    }

    [Test]
    public void ALitLandmark_IsLitWhileItsLightIsOn_AndLightsWhatIsByIt()
    {
        var go = new GameObject("road_lamp");
        var light = new GameObject("light");
        light.transform.SetParent(go.transform);
        light.transform.localPosition = new Vector3(0, 4, 0);
        var l = light.AddComponent<Light>();
        var mark = go.AddComponent<Landmark>();
        try
        {
            Assert.IsFalse(mark.IsLit, "not ticked");
            mark.lit = true;
            Assert.IsTrue(mark.IsLit);
            Assert.AreEqual(4f, mark.LightPoint.y, 0.01f, "looked at where its light is");
            Assert.IsTrue(BotSenses.NearLitLamp(new Vector3(3, 1, 0)), "lights what is by it");
            Assert.IsFalse(BotSenses.NearLitLamp(new Vector3(30, 1, 0)));
            l.enabled = false;
            Assert.IsFalse(mark.IsLit, "its light switched off");
            Assert.IsFalse(BotSenses.NearLitLamp(new Vector3(3, 1, 0)));
        }
        finally { Object.DestroyImmediate(go); }
    }
}
