using NUnit.Framework;
using UnityEngine;

// Stage 6a (D47): the player bot's light model, view cone and memory.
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

    static BotMemory MemoryWithSpots()
    {
        var m = new BotMemory();
        m.Reset(new[] { new Vector3(0, 0, 0), new Vector3(100, 0, 0), new Vector3(0, 0, 100) });
        return m;
    }

    [Test]
    public void Spots_StartUnknown_LampHintsOnlyUnchecked()
    {
        var m = MemoryWithSpots();
        Assert.AreEqual(3, m.CountSpots(BotMemory.SpotState.Unknown));
        m.SawLampNear(0, 1f);
        Assert.AreEqual(BotMemory.SpotState.Hinted, m.Spots[0].State);
        m.SawSpotEmpty(1, 2f);
        m.SawLampNear(1, 3f);
        Assert.AreEqual(BotMemory.SpotState.Empty, m.Spots[1].State, "a lamp does not undo what was seen");
        m.SawLampNear(-1, 3f);   // no spot near the lamp: nothing happens
    }

    [Test]
    public void Spots_CandleSeen_ThenEmptyOncePickedUp()
    {
        var m = MemoryWithSpots();
        m.SawCandleAt(2, 1f);
        Assert.AreEqual(BotMemory.SpotState.CandleSeen, m.Spots[2].State);
        m.SawSpotEmpty(2, 5f);
        Assert.AreEqual(BotMemory.SpotState.Empty, m.Spots[2].State);
        Assert.AreEqual(5f, m.Spots[2].ChangedAt);
    }

    [Test]
    public void NearestSpot_WithinRangeOnly()
    {
        var m = MemoryWithSpots();
        Assert.AreEqual(1, m.NearestSpot(new Vector3(90, 5, 0), 30f));
        Assert.AreEqual(-1, m.NearestSpot(new Vector3(50, 0, 50), 30f));
    }

    [Test]
    public void Stalker_LastSensed_IsTheNewerOfSeenAndHeard()
    {
        var m = MemoryWithSpots();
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
        Assert.AreEqual(0, m.Spots.Count);
    }
}
