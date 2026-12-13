using NUnit.Framework;
using UnityEngine;

// Stage 6c: the player bot's reactions to the Stalker (BotThreat), from what it perceived only.
public class PlayerBotThreatTests
{
    static BotMemory Memory()
    {
        var m = new BotMemory();
        m.Reset(null);
        return m;
    }

    static BotObjectives.Plan Explore() => new BotObjectives.Plan
    {
        Option = BotObjectives.Option.Explore, Target = 3, Goal = new Vector3(100, 0, 0), Arrive = 2f, Scan = true
    };

    static readonly BotSenses.Self Charged = new BotSenses.Self { Battery = 100f };

    // The Stalker seen walking from `from` towards the bot at the origin at `speed` m/s, sightings every 0.1 s
    // from time t0 to t1, with the threat perceiving each frame.
    static void SeeComing(BotMemory m, BotThreat t, Vector3 from, float speed, float t0, float t1)
    {
        Vector3 dir = (-from).normalized;
        for (float now = t0; now <= t1 + 1e-4f; now += 0.1f)
        {
            m.SetStalkerInView(true, from + dir * speed * (now - t0), now);
            t.Perceive(m, Vector3.zero, now);
        }
    }

    static BotThreat.Kind Choose(BotThreat t, BotMemory m, BotSenses.Self self, float now, out BotObjectives.Plan plan)
    {
        plan = Explore();
        return t.Choose(ref plan, m, self, Vector3.zero, 1.5f, 120f, now, null);
    }

    [Test]
    public void ASighting_IsTakenIn_OnlyAfterAReactionDelay()
    {
        var m = Memory();
        var t = new BotThreat();
        t.Reset(1);
        m.SetStalkerInView(true, new Vector3(20, 0, 0), 1f);
        t.Perceive(m, Vector3.zero, 1f);
        Assert.IsFalse(t.Now.Known, "not at once");
        t.Perceive(m, Vector3.zero, 1f + t.reactionMax + 0.01f);
        Assert.IsTrue(t.Now.Known);
        Assert.AreEqual(20f, t.Now.Distance, 1e-3f);
    }

    [Test]
    public void Close_AndComing_WithBattery_Stuns_ThenRuns()
    {
        var m = Memory();
        var t = new BotThreat();
        t.Reset(1);
        SeeComing(m, t, new Vector3(16, 0, 0), 6f, 0f, 1f);   // ends 10 m away, coming
        Assert.IsTrue(t.Now.Coming);
        Assert.AreEqual(BotThreat.Kind.Stun, Choose(t, m, Charged, 1f, out var plan));
        Assert.AreEqual(BotObjectives.LightWish.On, plan.Light);
        Assert.IsTrue(plan.HasLook);
        Assert.Greater(plan.LookAt.y, 0.5f, "aims at the chest, not the feet");
        // Held in view, in the beam: after stunHoldTime it counts as stunned and runs.
        var kind = BotThreat.Kind.Stun;
        float now = 1f;
        while (kind == BotThreat.Kind.Stun && now < 3f)
        {
            now += 0.1f;
            m.SetStalkerInView(true, new Vector3(10, 0, 0), now);
            t.Perceive(m, Vector3.zero, now);
            kind = Choose(t, m, Charged, now, out plan);
        }
        Assert.AreEqual(BotThreat.Kind.Flee, kind, "after the stun: run");
        Assert.AreEqual(1f + t.stunHoldTime, now, 0.15f);
        Assert.IsTrue(plan.SprintAlways);
        // It keeps running while the Stalker is stunned, even out of view.
        m.SetStalkerInView(false, default, now + 0.1f);
        t.Perceive(m, Vector3.zero, now + 5f);
        Assert.AreEqual(BotThreat.Kind.Flee, Choose(t, m, Charged, now + 5f, out plan));
        Assert.Less(plan.Goal.x, 0f, "away from it");
    }

    [Test]
    public void NoBattery_Coming_Runs()
    {
        var m = Memory();
        var t = new BotThreat();
        t.Reset(1);
        SeeComing(m, t, new Vector3(16, 0, 0), 6f, 0f, 1f);
        var flat = new BotSenses.Self { Battery = 5f };
        Assert.AreEqual(BotThreat.Kind.Flee, Choose(t, m, flat, 1f, out var plan));
        Assert.Greater(Vector3.Dot(plan.Goal, Vector3.left), 0f, "away from it");
    }

    [Test]
    public void OutOfSight_HidesInASpotNearerToItThanToTheStalker()
    {
        var m = Memory();
        var t = new BotThreat();
        t.Reset(1);
        m.SawHidingSpot(0, "bush_far", new Bounds(new Vector3(25, 0.5f, 0), new Vector3(3, 1, 3)), 0f);   // towards the Stalker
        m.SawHidingSpot(1, "bush_near", new Bounds(new Vector3(-12, 0.5f, 0), new Vector3(3, 1, 3)), 0f);
        SeeComing(m, t, new Vector3(28, 0, 0), 12f, 0f, 1f);   // hunting, ends 16 m away
        m.SetStalkerInView(false, default, 1.1f);
        t.Perceive(m, Vector3.zero, 1.1f);
        Assert.AreEqual(BotThreat.Kind.Hide, Choose(t, m, Charged, 1.1f, out var plan));
        Assert.AreEqual(1, plan.Target);
        Assert.AreEqual(BotObjectives.LightWish.Off, plan.Light);
    }

    [Test]
    public void FarAndNotComing_Sneaks_KeepingTheObjective()
    {
        var m = Memory();
        var t = new BotThreat();
        t.Reset(1);
        SeeComing(m, t, new Vector3(50, 0, 0), 0f, 0f, 1f);   // standing 50 m away
        Assert.AreEqual(BotThreat.Kind.Sneak, Choose(t, m, Charged, 1f, out var plan));
        Assert.AreEqual(BotObjectives.Option.Explore, plan.Option);
        Assert.IsTrue(plan.Crouch);
        Assert.IsFalse(plan.Sprint);
        // Long out of mind: nothing.
        m.SetStalkerInView(false, default, 1.1f);
        t.Perceive(m, Vector3.zero, 40f);
        Assert.AreEqual(BotThreat.Kind.None, Choose(t, m, Charged, 40f, out _));
    }

    [Test]
    public void HuntingHeardBehind_WithBattery_TurnsToFaceIt_ElseRuns()
    {
        var m = Memory();
        var t = new BotThreat();
        t.Reset(1);
        m.HeardStalker(new Vector3(0, 0, -20), "stalker_footstep_run", 20f, 1f);
        t.Perceive(m, Vector3.zero, 1f);
        t.Perceive(m, Vector3.zero, 1f + t.reactionMax + 0.01f);
        float now = 1f + t.reactionMax + 0.01f;
        Assert.AreEqual(BotThreat.Kind.Face, Choose(t, m, Charged, now, out var plan));
        Assert.AreEqual(BotObjectives.LightWish.On, plan.Light);
        Assert.Less(plan.LookAt.z, 0f, "looks back towards the sound");
        var t2 = new BotThreat();
        t2.Reset(1);
        t2.Perceive(m, Vector3.zero, 1f);
        t2.Perceive(m, Vector3.zero, now);
        Assert.AreEqual(BotThreat.Kind.Flee, Choose(t2, m, new BotSenses.Self { Battery = 5f }, now, out _));
    }

    [Test]
    public void Light_KeepsAReserveInTheDark_ButAStunUsesIt()
    {
        var auto = BotObjectives.LightWish.Auto;
        Assert.IsFalse(PlayerBot.WantsLight(auto, false, true, 90f, 21f, 30f), "daylight: off");
        Assert.IsTrue(PlayerBot.WantsLight(auto, true, true, 40f, 21f, 30f));
        Assert.IsFalse(PlayerBot.WantsLight(auto, true, true, 29f, 21f, 30f), "below the reserve: off");
        Assert.IsFalse(PlayerBot.WantsLight(auto, true, false, 45f, 21f, 30f), "not on again until 50 %");
        Assert.IsTrue(PlayerBot.WantsLight(auto, true, false, 50f, 21f, 30f));
        Assert.IsTrue(PlayerBot.WantsLight(BotObjectives.LightWish.On, false, false, 25f, 21f, 30f), "a stun uses the reserve");
        Assert.IsFalse(PlayerBot.WantsLight(BotObjectives.LightWish.On, false, false, 15f, 21f, 30f), "below the relight level");
        Assert.IsFalse(PlayerBot.WantsLight(BotObjectives.LightWish.Off, true, true, 90f, 21f, 30f));
    }

    [Test]
    public void InViewWithin40m_EvenStanding_RunsOutOfSight()
    {
        var m = Memory();
        var t = new BotThreat();
        t.Reset(1);
        SeeComing(m, t, new Vector3(25, 0, 0), 0f, 0f, 1f);   // standing 25 m away, watching
        Assert.AreEqual(BotThreat.Kind.Flee, Choose(t, m, Charged, 1f, out var plan));
        Assert.IsTrue(plan.SprintAlways);
    }

    [Test]
    public void Fleeing_UsesANewTunnelLeadingAway_AndFinishesACrossing()
    {
        var m = Memory();
        var t = new BotThreat();
        // A tunnel 10 m to the left, its other mouth 60 m on; the Stalker comes from the right.
        m.SawLandmark(1, "tnlA", "tunnel", new Vector3(-10, 0, 0), 0f, null, crossed: true, partner: new Vector3(-70, 0, 0));
        Assert.AreEqual(new Vector3(-10, 0, 0), t.CrossingEscape(m, Vector3.zero, new Vector3(25, 0, 0)));
        Assert.IsNull(t.CrossingEscape(m, Vector3.zero, new Vector3(-30, 0, 0)), "the Stalker is that way");
        m.VisitLandmarks(new Vector3(-8, 0, 0), Vector3.left, 15f, 5f, 30f);   // in the tunnel
        Assert.AreEqual(new Vector3(-70, 0, 0), t.CrossingEscape(m, new Vector3(-20, 0, 0), new Vector3(5, 0, 0)), "on through");
        Assert.IsNull(t.CrossingEscape(m, new Vector3(-20, 0, 0), new Vector3(-60, 0, 0)), "not into its arms");
        var plan = new BotObjectives().Choose(m, default, new Vector3(-20, 0, 0), 0f);
        Assert.AreEqual(BotObjectives.Option.Landmark, plan.Option, "half through: finishes the crossing before anything else");
        Assert.AreEqual(new Vector3(-70, 0, 0), plan.Goal);
    }

    [Test]
    public void AfterTheRitual_IgnoresIt()
    {
        var m = Memory();
        var t = new BotThreat();
        t.Reset(1);
        SeeComing(m, t, new Vector3(16, 0, 0), 6f, 0f, 1f);
        var done = new BotSenses.Self { Battery = 100f, RitualComplete = true };
        Assert.AreEqual(BotThreat.Kind.None, Choose(t, m, done, 1f, out _));
    }

    [Test]
    public void Charging_StandsAndStuns_LightOnItsChest()
    {
        var m = Memory();
        var t = new BotThreat();
        t.Reset(1);
        SeeComing(m, t, new Vector3(40, 0, 0), 20f, 0f, 0.8f);   // charging, ends 24 m away
        Assert.IsTrue(t.Now.Hunting);
        Assert.AreEqual(BotThreat.Kind.Stun, Choose(t, m, Charged, 0.8f, out var plan), "stands to stun, not runs");
        Assert.Greater(plan.LookAt.y, 0.5f, "eyes on its chest");
        Assert.AreEqual(BotObjectives.LightWish.On, plan.Light, "light on it, ready");
        SeeComing(m, t, new Vector3(40, 0, 0) + new Vector3(-16, 0, 0), 20f, 0.9f, 1.4f);  // on to 12 m away
        Assert.AreEqual(BotThreat.Kind.Stun, Choose(t, m, Charged, 1.4f, out plan), "holds the beam on it");
        Assert.Greater(plan.LookAt.y, 0.5f);
    }

    [Test]
    public void RightNextToIt_OutOfView_TurnsWithTheLight_NotSneaks()
    {
        var m = Memory();
        var t = new BotThreat();
        t.Reset(1);
        SeeComing(m, t, new Vector3(4, 0, 0), 0f, 0f, 1f);
        m.SetStalkerInView(false, default, 1.1f);
        t.Perceive(m, Vector3.zero, 2.5f);
        Assert.AreEqual(BotThreat.Kind.Face, Choose(t, m, Charged, 2.5f, out var plan));
        Assert.AreEqual(BotObjectives.LightWish.On, plan.Light);
    }

    [Test]
    public void Alerted_ANewGlimpseIsTakenInFaster()
    {
        var m = Memory();
        var t = new BotThreat();
        t.Reset(3);
        m.HeardStalker(new Vector3(15, 0, 0), "stalker_scream", 15f, 1f);
        t.Perceive(m, Vector3.zero, 1f);
        t.Perceive(m, Vector3.zero, 1f + t.reactionMax + 0.01f);   // heard and taken in
        float now = 1.7f;
        m.SetStalkerInView(true, new Vector3(5, 0, 0), now);
        t.Perceive(m, Vector3.zero, now);
        t.Perceive(m, Vector3.zero, now + t.alertMax + 0.01f);
        Assert.IsTrue(t.Now.InView, "within alertMax, not reactionMax");
    }

    [Test]
    public void AfterAStun_KeepsItsObjectivesAwayFromThatSpot_WithoutRunningOff()
    {
        var m = Memory();
        var t = new BotThreat();
        t.Reset(1);
        for (float now = 0f; now < 2f; now += 0.1f)
        {
            m.SetStalkerInView(true, new Vector3(5, 0, 0), now);
            t.Perceive(m, Vector3.zero, now);
            Choose(t, m, Charged, now, out _);
        }
        Assert.Greater(t.LastStunAt, 0f, "a stun happened");
        Assert.AreEqual(5f, t.AvoidPoint.x, 0.5f);
        m.SetStalkerInView(false, default, 2f);
        float later = 2f + t.fleeAfterStun + 1f;   // done running; long out of sight
        t.Perceive(m, new Vector3(-60, 0, 0), later);
        var near = Explore(); near.Goal = new Vector3(20, 0, 0);
        Assert.AreNotEqual(BotThreat.Kind.Flee, t.Choose(ref near, m, Charged, new Vector3(-60, 0, 0), 1.5f, 120f, later, null),
                           "no more running legs: the objectives keep away instead");

        // The objectives: a candle near the stun spot waits, one elsewhere is taken; afterwards the near one again.
        m.SawCandle(1, new Vector3(10, 0, 0), later);
        m.SawCandle(2, new Vector3(-100, 0, 0), later);
        var o = new BotObjectives();
        o.Avoid(t.AvoidPoint, t.avoidRadius, t.AvoidUntil);
        Assert.AreEqual(2, o.Choose(m, default, Vector3.zero, later).Target, "the near one is by the Stalker: the other");
        Assert.AreEqual(1, o.Choose(m, default, Vector3.zero, t.AvoidUntil + 1f).Target, "later: the near one");
    }

    [Test]
    public void Fleeing_KeepsOneWay_UntilTheStalkerIsAhead()
    {
        var m = Memory();
        var t = new BotThreat();
        t.Reset(1);
        var self = new BotSenses.Self { Battery = 0f };   // cannot stun: runs
        m.SetStalkerInView(true, new Vector3(-10, 0, 0), 0f);
        t.Perceive(m, Vector3.zero, 0f);
        t.Perceive(m, Vector3.zero, 1f);
        var plan = Explore();
        Assert.AreEqual(BotThreat.Kind.Flee, t.Choose(ref plan, m, self, Vector3.zero, 1.5f, 120f, 1f, null));
        Assert.Greater(plan.Goal.x, 20f);
        // It shows up off to one side behind: the bot keeps running the same way.
        m.SetStalkerInView(true, new Vector3(-10, 0, -8), 1.2f);
        for (float now = 1.2f; now < 3.5f; now += 0.1f) t.Perceive(m, Vector3.zero, now);
        plan = Explore();
        t.Choose(ref plan, m, self, Vector3.zero, 1.5f, 120f, 3.5f, null);
        Assert.Less(Mathf.Abs(plan.Goal.z), 3f, "not turned towards straight away from the new sighting");
        // It shows up ahead: a new way.
        m.SetStalkerInView(true, new Vector3(20, 0, 0), 3.6f);
        for (float now = 3.6f; now < 5.5f; now += 0.1f) t.Perceive(m, Vector3.zero, now);
        plan = Explore();
        t.Choose(ref plan, m, self, Vector3.zero, 1.5f, 120f, 5.5f, null);
        Assert.Less(plan.Goal.x, 0f);
    }

    [Test]
    public void AfterAStun_RunsOn_UntilWellClearOfIt()
    {
        var m = Memory();
        var t = new BotThreat();
        t.Reset(1);
        for (float now = 0f; now < 2f; now += 0.1f)
        {
            m.SetStalkerInView(true, new Vector3(5, 0, 0), now);
            t.Perceive(m, Vector3.zero, now);
            Choose(t, m, Charged, now, out _);
        }
        Assert.Greater(t.LastStunAt, 0f, "a stun happened");
        m.SetStalkerInView(false, default, 2f);
        float later = 2f + t.fleeAfterStun + 1f;
        t.Perceive(m, new Vector3(-20, 0, 0), later);
        var plan = Explore();
        Assert.AreEqual(BotThreat.Kind.Flee, t.Choose(ref plan, m, Charged, new Vector3(-20, 0, 0), 1.5f, 120f, later, null), "25 m off: still running");
        plan = Explore();
        Assert.AreNotEqual(BotThreat.Kind.Flee, t.Choose(ref plan, m, Charged, new Vector3(-70, 0, 0), 1.5f, 120f, later, null), "75 m off: clear");
    }

    [Test]
    public void AfterAStun_WithEveryCandle_SprintsToTheCircle_NotAway()
    {
        var m = Memory();
        var t = new BotThreat();
        t.Reset(1);
        var place = new BotObjectives.Plan { Option = BotObjectives.Option.Place, Target = -1, Goal = new Vector3(40, 0, 0), Arrive = 2f };
        BotThreat.Kind kind = BotThreat.Kind.None;
        for (float now = 0f; now < 2f; now += 0.1f)
        {
            m.SetStalkerInView(true, new Vector3(5, 0, 0), now);
            t.Perceive(m, Vector3.zero, now);
            var plan = place;
            kind = t.Choose(ref plan, m, Charged, Vector3.zero, 1.5f, 120f, now, null);
            if (t.LastStunAt >= 0f) { Assert.AreEqual(BotThreat.Kind.None, kind); break; }
        }
        Assert.Greater(t.LastStunAt, 0f, "a stun happened");
        var after = place;
        Assert.AreEqual(BotThreat.Kind.None, t.Choose(ref after, m, Charged, Vector3.zero, 1.5f, 120f, 3f, null));
        Assert.AreEqual(BotObjectives.Option.Place, after.Option);
        Assert.IsTrue(after.SprintAlways, "sprinting to the circle while it is stunned");
    }
}
