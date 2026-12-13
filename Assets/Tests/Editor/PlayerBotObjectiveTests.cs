using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

// Stage 6b (D47, reworked by D48): the player bot's exploration, objective loop and look control.
public class PlayerBotObjectiveTests
{
    // A row of cells 10 m apart along +x, from x = -100 to 100.
    static BotExploreMap Row()
    {
        var cells = new List<Vector3>();
        for (int x = -100; x <= 100; x += 10) cells.Add(new Vector3(x + 5, 0, 5));
        return new BotExploreMap(cells, 10f);
    }

    static BotMemory Memory(BotExploreMap map = null)
    {
        var m = new BotMemory();
        m.Reset(map ?? Row());
        return m;
    }

    [Test]
    public void ExploreMap_CoversNearAndSeenCells_Only()
    {
        var map = Row();
        map.Look(new Vector3(5, 0, 5), p => false);   // sees nothing: only what is close
        Assert.AreEqual(1, map.CoveredCount);
        map.Look(new Vector3(5, 0, 5), p => p.x > 0f);   // clear view to the right, up to lookCover
        Assert.IsTrue(map.IsCovered(map.Cells.FindIndex(c => c.x == 35)));
        Assert.IsFalse(map.IsCovered(map.Cells.FindIndex(c => c.x == 45)), "beyond lookCover");
        Assert.IsFalse(map.IsCovered(map.Cells.FindIndex(c => c.x == -15)), "not in view");
        map.ForgetAll();
        Assert.AreEqual(0, map.CoveredCount);
    }

    [Test]
    public void ExploreMap_GoesOnAhead_RatherThanBack()
    {
        var map = Row();
        Vector3 at = new Vector3(5, 0, 5);
        map.Look(at, p => false);
        int ahead = map.Next(at, Vector3.right, null, null);
        Assert.Greater(map.Cells[ahead].x, at.x, "walking right: carries on right");
        int behind = map.Next(at, Vector3.left, null, null);
        Assert.Less(map.Cells[behind].x, at.x);
        // Ground around a lamp it reached is searched first, even behind it.
        int lamp = map.Next(at, Vector3.right, new[] { new Vector3(-35, 4, 5) }, null);
        Assert.Less(map.Cells[lamp].x, at.x);
    }

    [Test]
    public void ExploreMap_KeepsOffTheHills_UnlessFarCloser()
    {
        // Two cells 30 m away either side: the one to the left is 15 m uphill.
        var map = new BotExploreMap(new[] { new Vector3(-25, 15, 5), new Vector3(35, 0, 5) }, 10f);
        Assert.AreEqual(1, map.Next(new Vector3(5, 0, 5), Vector3.zero, null, null), "the flat one");
        // Uphill but much nearer still wins: it is a weight, not a wall.
        var near = new BotExploreMap(new[] { new Vector3(15, 2, 5), new Vector3(95, 0, 5) }, 10f);
        Assert.AreEqual(0, near.Next(new Vector3(5, 0, 5), Vector3.zero, null, null));
    }

    [Test]
    public void AtTheStart_SetsOffTheWayItFaces()
    {
        var m = Memory();
        m.Explored.Look(new Vector3(5, 0, 5), p => false);   // the ground it stands on is seen
        var o = new BotObjectives();
        var plan = o.Choose(m, default, new Vector3(5, 0, 5), 0f, Vector3.left);
        Assert.AreEqual(BotObjectives.Option.LookAround, plan.Option, "first a look around");
        Assert.IsTrue(plan.HasLook);
        plan = o.Choose(m, default, new Vector3(5, 0, 5), o.lookAroundTime + 0.1f, Vector3.left);
        Assert.AreEqual(BotObjectives.Option.Explore, plan.Option);
        Assert.Less(plan.Goal.x, 5f, "facing left: explores left first");
        m = Memory();
        m.Explored.Look(new Vector3(5, 0, 5), p => false);
        o = new BotObjectives();
        o.Choose(m, default, new Vector3(5, 0, 5), 0f, Vector3.right);
        plan = o.Choose(m, default, new Vector3(5, 0, 5), o.lookAroundTime + 0.1f, Vector3.right);
        Assert.Greater(plan.Goal.x, 5f);
    }

    [Test]
    public void AfterADetour_ExploresFromWhereItIs_NotTheOldTarget()
    {
        var m = Memory();
        var o = new BotObjectives();
        Vector3 at = new Vector3(5, 0, 5);
        m.Explored.Look(at, p => false);
        int before = o.Choose(m, default, at, 0f, Vector3.left).Target;   // the look-around
        before = o.Choose(m, default, at, o.lookAroundTime + 0.1f, Vector3.left).Target;
        Assert.Less(m.Explored.Cells[before].x, 5f, "heading left");
        // A landmark far to the right draws it over; once there, the ground near it comes next.
        m.SawLandmark(1, "tent", "building", new Vector3(85, 0, 5), 5f);
        Assert.AreEqual(BotObjectives.Option.Landmark, o.Choose(m, default, at, 5f, Vector3.left).Option);
        Vector3 there = new Vector3(80, 0, 5);
        m.Explored.Look(there, p => false);
        m.VisitLandmarks(there, Vector3.right, 15f, 5f, 30f);
        var plan = o.Choose(m, default, there, 20f, Vector3.left);
        Assert.AreEqual(BotObjectives.Option.Explore, plan.Option);
        Assert.Greater(plan.Goal.x, 50f, "near where it is now, not back where it was heading before");
    }

    [Test]
    public void InATunnel_ACandleItSees_ComesBeforeGettingThrough()
    {
        var m = Memory();
        var o = new BotObjectives();
        m.SawLandmark(1, "stalkerTnl", "tunnel", new Vector3(0, 0, 0), 0f, null, crossed: true, axis: Vector3.forward);
        m.VisitLandmarks(new Vector3(0, 0, 2), Vector3.forward, 15f, 5f, 30f);   // in the tunnel
        m.SawCandle(4, new Vector3(3, 0, 20), 1f);
        var plan = o.Choose(m, default, new Vector3(0, 0, 10), 1f);
        Assert.AreEqual(BotObjectives.Option.Collect, plan.Option, "the candle first (owner, 2026-12-07)");
        Assert.AreEqual("candle", plan.Interact);
        m.CandleGone(4);
        Assert.AreEqual(BotObjectives.Option.Landmark, o.Choose(m, default, new Vector3(3, 0, 20), 2f).Option, "then on through");
    }

    [Test]
    public void AfterTheRitual_WithoutTheTruck_SearchesTheLargestUnseenStretch()
    {
        // A field 350 by 90 m: a gap of 2 unseen cells near on the left, and a large unseen stretch far on the right.
        var cells = new List<Vector3>();
        for (int x = -50; x <= 300; x += 10)
            for (int z = -40; z <= 40; z += 10) cells.Add(new Vector3(x + 5, 0, z + 5));
        var map = new BotExploreMap(cells, 10f);
        for (int i = 0; i < map.Cells.Count; i++)
        {
            float x = map.Cells[i].x;
            bool gapNear = (x == -25 || x == -15) && map.Cells[i].z == 5;
            bool stretchFar = x >= 165;
            if (!gapNear && !stretchFar) map.Cover(i);
        }
        Vector3 at = new Vector3(5, 0, 5);
        Assert.Less(map.Cells[map.Next(at, Vector3.zero, null, null)].x, 0f, "normally: the gap near it");
        Assert.Greater(map.Cells[map.Next(at, Vector3.zero, null, null, wide: true)].x, 165f, "wide: the big unseen stretch");

        var m = new BotMemory();
        m.Reset(map);
        var done = new BotSenses.Self { RitualComplete = true };
        var plan = new BotObjectives().Choose(m, done, at, 0f);
        Assert.AreEqual(BotObjectives.Option.Explore, plan.Option);
        Assert.Greater(plan.Goal.x, 165f, "after the ritual, truck unseen: searches wide");
    }

    [Test]
    public void LookAround_TurnsOnce_ThenNeverAgain()
    {
        var m = Memory();
        var o = new BotObjectives();
        Vector3 at = new Vector3(5, 0, 5);
        var dirs = new List<Vector3>();
        for (float t = 0f; t < o.lookAroundTime; t += 0.5f)
        {
            var p = o.Choose(m, default, at, t, Vector3.forward);
            Assert.AreEqual(BotObjectives.Option.LookAround, p.Option);
            Vector3 d = p.LookAt - at; d.y = 0f;
            dirs.Add(d.normalized);
        }
        Assert.IsTrue(dirs.Exists(d => Vector3.Dot(d, Vector3.back) > 0.9f), "looks behind at some point");
        Assert.AreNotEqual(BotObjectives.Option.LookAround, o.Choose(m, default, at, o.lookAroundTime + 0.1f, Vector3.forward).Option);
        Assert.AreNotEqual(BotObjectives.Option.LookAround, o.Choose(m, default, at, 100f, Vector3.forward).Option);
    }

    [Test]
    public void FirstTimePlayer_KnowsNothing_SoExplores()
    {
        var m = Memory();
        var plan = new BotObjectives().Choose(m, default, new Vector3(5, 0, 5), 0f);
        Assert.AreEqual(BotObjectives.Option.Explore, plan.Option);
        Assert.IsTrue(plan.Scan, "looks around while exploring");
        Assert.IsTrue(plan.Sprint, "may sprint to far ground (the driver walks short legs)");
        Assert.IsFalse(plan.HasLook);
    }

    [Test]
    public void Collect_ASeenCandle_ThenALamp_BeforeExploring()
    {
        var m = Memory();
        var o = new BotObjectives();
        m.SawLamp(4, new Vector3(60, 6, 5), 0f);
        Assert.AreEqual(BotObjectives.Option.Lamp, o.Choose(m, default, Vector3.zero, 0f).Option);
        m.SawCandle(2, new Vector3(-40, 0, 5), 0f);
        var plan = o.Choose(m, default, Vector3.zero, 0f);
        Assert.AreEqual(BotObjectives.Option.Collect, plan.Option);
        Assert.AreEqual(2, plan.Target);
        Assert.AreEqual("candle", plan.Interact);
        Assert.IsFalse(plan.HasLook, "far away: looks where it walks, not at the ground");
        plan = o.Choose(m, default, new Vector3(-36, 0, 5), 1f);
        Assert.IsTrue(plan.HasLook, "close: looks at the candle");
        m.CandleGone(2);
        Assert.AreEqual(BotObjectives.Option.Lamp, o.Choose(m, default, Vector3.zero, 2f).Option);
        m.ReachLamps(new Vector3(60, 0, 5), 10f);
        Assert.AreEqual(BotObjectives.Option.Explore, o.Choose(m, default, Vector3.zero, 3f).Option);
    }

    [Test]
    public void ATent_IsPassedBy_LookingAtIt()
    {
        var m = Memory();
        var o = new BotObjectives();
        Assert.AreEqual(BotObjectives.Option.Explore, o.Choose(m, default, Vector3.zero, 0f).Option, "knows none");
        m.SawLandmark(2, "campTent", "building", new Vector3(70, 0, 5), 0f, new Vector3(70, 9, 5));
        var plan = o.Choose(m, default, Vector3.zero, 1f);
        Assert.AreEqual(BotObjectives.Option.Landmark, plan.Option);
        Assert.IsFalse(plan.HasLook, "far: looks where it goes");
        plan = o.Choose(m, default, new Vector3(45, 0, 5), 2f);
        Assert.IsTrue(plan.HasLook, "near: looks at it");
        m.SawLamp(0, new Vector3(-50, 6, 5), 1f);
        Assert.AreEqual(BotObjectives.Option.Lamp, o.Choose(m, default, Vector3.zero, 2f).Option, "a lit lamp comes first");
        m.ReachLamps(new Vector3(-50, 0, 5), 10f);
        Assert.AreEqual(0, m.VisitLandmarks(new Vector3(40, 0, 5), Vector3.right, 15f, 5f, 30f));
        Assert.AreEqual(1, m.VisitLandmarks(new Vector3(57, 0, 5), Vector3.right, 15f, 5f, 30f), "passing within 15 m");
        Assert.AreEqual(BotObjectives.Option.Explore, o.Choose(m, default, new Vector3(57, 0, 5), 3f).Option);
    }

    [Test]
    public void ATunnel_IsCrossedToItsOtherMouth_ABridgeOnAlongTheWay()
    {
        var m = Memory();
        var o = new BotObjectives();
        m.SawLandmark(1, "tnlA", "tunnel", new Vector3(50, 0, 0), 0f, null, crossed: true, partner: new Vector3(50, 0, 80));
        m.SawLandmark(2, "tnlB", "tunnel", new Vector3(50, 0, 80), 0f, null, crossed: true, partner: new Vector3(50, 0, 0));
        Assert.AreEqual(new Vector3(50, 0, 0), o.Choose(m, default, Vector3.zero, 0f).Goal, "the near mouth first");
        m.VisitLandmarks(new Vector3(48, 0, 0), Vector3.right, 15f, 5f, 30f);
        var plan = o.Choose(m, default, new Vector3(48, 0, 0), 1f);
        Assert.AreEqual(new Vector3(50, 0, 80), plan.Goal, "then through to the other mouth");
        m.VisitLandmarks(new Vector3(50, 0, 78), Vector3.forward, 15f, 5f, 30f);
        Assert.IsTrue(m.Landmarks.TrueForAll(l => l.Visited), "through the tunnel: both mouths done");
        Assert.AreEqual(BotObjectives.Option.Explore, o.Choose(m, default, new Vector3(50, 0, 78), 2f).Option);

        var b = Memory();
        b.SawLandmark(3, "bridge", "bridge", new Vector3(20, 0, 0), 0f, null, crossed: true);
        b.VisitLandmarks(new Vector3(17, 0, 0), Vector3.right, 15f, 5f, 30f);
        Assert.AreEqual(new Vector3(50, 0, 0), new BotObjectives().Choose(b, default, new Vector3(17, 0, 0), 1f).Goal, "on across, 30 m");
        // Two ends of a bridge (partners): reaching the far end is the crossing, not 30 m along the way it came.
        var e = Memory();
        e.SawLandmark(4, "bridge_w", "bridge", new Vector3(0, 0, 0), 0f, null, crossed: true, partner: new Vector3(0, 0, 60));
        e.VisitLandmarks(new Vector3(0, 0, 2), Vector3.forward, 15f, 5f, 30f);
        e.VisitLandmarks(new Vector3(0, 0, 32), Vector3.forward, 15f, 5f, 30f);
        Assert.IsFalse(e.Landmarks[0].Visited, "halfway is not over");
        Assert.AreEqual(new Vector3(0, 0, 60), new BotObjectives().Choose(e, default, new Vector3(0, 0, 32), 2f).Goal);
        e.VisitLandmarks(new Vector3(0, 0, 58), Vector3.forward, 15f, 5f, 30f);
        Assert.IsTrue(e.Landmarks[0].Visited);
        // A lone bridge landmark is crossed along its own axis, whatever angle it is come at from.
        var g = Memory();
        g.SawLandmark(5, "bridge", "bridge", Vector3.zero, 0f, null, crossed: true, axis: Vector3.forward);
        g.VisitLandmarks(new Vector3(3, 0, -2), new Vector3(1, 0, 0.5f).normalized, 15f, 5f, 30f);   // from the side
        Assert.AreEqual(new Vector3(0, 0, 30), g.Landmarks[0].FarSide, "along the deck, not off its side");
        var h = Memory();
        h.SawLandmark(5, "bridge", "bridge", Vector3.zero, 0f, null, crossed: true, axis: Vector3.forward);
        h.VisitLandmarks(new Vector3(-2, 0, 3), new Vector3(0.6f, 0, -0.8f), 15f, 5f, 30f);   // going the other way
        Assert.AreEqual(new Vector3(0, 0, -30), h.Landmarks[0].FarSide);
    }

    [Test]
    public void Place_OnlyOnceTheCircleIsFound_AndEnoughCandlesCarried()
    {
        var m = Memory();
        var o = new BotObjectives();
        var self = new BotSenses.Self { CandlesCarried = 3 };
        Assert.AreEqual(BotObjectives.Option.Explore, o.Choose(m, self, Vector3.zero, 0f).Option, "circle not found yet");
        m.SawRitual(new Vector3(0, 0, -200), 3);
        self.CandlesCarried = 2;
        Assert.AreEqual(BotObjectives.Option.Explore, o.Choose(m, self, Vector3.zero, 0f).Option, "one more to find");
        self.CandlesCarried = 3;
        var plan = o.Choose(m, self, Vector3.zero, 0f);
        Assert.AreEqual(BotObjectives.Option.Place, plan.Option);
        Assert.AreEqual("ritual_site", plan.Interact);
        Assert.IsTrue(plan.Sprint);
    }

    [Test]
    public void Wait_DuringTheCeremony_ThenEscapeToTheTruckItSaw()
    {
        var m = Memory();
        var o = new BotObjectives();
        m.SawRitual(new Vector3(0, 0, -200), 3);
        var self = new BotSenses.Self { CandlesPlaced = 3 };
        var plan = o.Choose(m, self, Vector3.zero, 0f);
        Assert.AreEqual(BotObjectives.Option.Wait, plan.Option);
        Assert.Greater(plan.LookAt.y, 1f, "watches the circle, not the ground");
        self.RitualComplete = true;
        Assert.AreEqual(BotObjectives.Option.Explore, o.Choose(m, self, Vector3.zero, 0f).Option, "truck not seen: looks for it");
        m.SawTruck(new Vector3(0, 0, -300));
        plan = o.Choose(m, self, Vector3.zero, 0f);
        Assert.AreEqual(BotObjectives.Option.Escape, plan.Option);
        Assert.AreEqual("truck", plan.Interact);
    }

    [Test]
    public void GiveUp_UnreachableCell_AndAStaleCandle()
    {
        var m = Memory();
        var o = new BotObjectives();
        var plan = o.Choose(m, default, new Vector3(5, 0, 5), 0f);
        o.GiveUp(m, plan.Option, plan.Target, 0f);
        Assert.AreNotEqual(plan.Target, o.Choose(m, default, new Vector3(5, 0, 5), 0f).Target);

        // Standing at a candle without the prompt for checkTime: skipped.
        m.SawCandle(1, new Vector3(50, 0, 0), 0f);
        var at = new Vector3(50, 0, 1);
        float t = 200f;
        Assert.AreEqual(BotObjectives.Option.Collect, o.Choose(m, default, at, t).Option);
        Assert.AreEqual(BotObjectives.Option.Collect, o.Choose(m, default, at, t + 1f).Option);
        Assert.AreNotEqual(BotObjectives.Option.Collect, o.Choose(m, default, at, t + o.checkTime + 0.1f).Option);
        Assert.AreEqual(BotObjectives.Option.Collect, o.Choose(m, default, new Vector3(5, 0, 5), t + o.checkTime + o.giveUpTime + 1f).Option, "back after giveUpTime");
    }

    [Test]
    public void LookStep_TurnsTowardsThePoint_AtMostTheStep()
    {
        Vector3 eye = Vector3.zero;
        Vector2 step = BotDriver.LookStep(eye, Vector3.forward, new Vector3(10, 0, 0), 5f);
        Assert.AreEqual(5f, step.x, 1e-3f);     // 90 degrees to the right, clamped
        Assert.AreEqual(0f, step.y, 1e-3f);
        step = BotDriver.LookStep(eye, Vector3.forward, new Vector3(0, -1, 1), 90f);
        Assert.AreEqual(0f, step.x, 1e-3f);
        Assert.AreEqual(-45f, step.y, 1e-2f);   // down at a candle on the ground
        step = BotDriver.LookStep(eye, Vector3.forward, new Vector3(-1, 0, 10), 90f);
        Assert.Less(step.x, 0f);                // to the left
    }

    // A square of cells 10 m apart, from -100 to 100 on both axes.
    static BotExploreMap Square()
    {
        var cells = new List<Vector3>();
        for (int x = -100; x < 100; x += 10)
            for (int z = -100; z < 100; z += 10) cells.Add(new Vector3(x + 5, 0, z + 5));
        return new BotExploreMap(cells, 10f);
    }

    [Test]
    public void LookAhead_WalksTowardOpenGroundAhead_ThenTurnsToOpenGroundAtTheSide()
    {
        var map = Square();
        var m = Memory(map);
        var o = new BotObjectives();
        // Everything within 40 m looked over (no spot right by it left to look behind).
        CoverWithin(map, new Vector3(5, 0, 5), 40f);
        o.Choose(m, default, new Vector3(-5, 0, 5), 0f);
        var plan = o.Choose(m, default, new Vector3(5, 0, 5), 20f);   // heading +x
        Assert.AreEqual(BotObjectives.Option.Explore, plan.Option);
        Assert.IsTrue(plan.Ahead, "open ground in sight: look-ahead");
        Assert.Greater(plan.Goal.x, 15f, "straight on");
        Assert.Less(Mathf.Abs(plan.Goal.z - 5f), 12f);
        // Everything ahead looked over; open ground only off to one side (z 40 and beyond): it turns that way.
        for (int i = 0; i < map.Cells.Count; i++) if (map.Cells[i].z < 50f) map.Cover(i);
        plan = o.Choose(m, default, new Vector3(5, 0, 5), 40f);
        Assert.IsTrue(plan.Ahead);
        Assert.Greater(plan.Goal.z, 20f, "to the side with unseen ground");
    }

    static void CoverWithin(BotExploreMap map, Vector3 p, float r)
    {
        for (int i = 0; i < map.Cells.Count; i++)
            if (Vector2.Distance(new Vector2(map.Cells[i].x, map.Cells[i].z), new Vector2(p.x, p.z)) <= r) map.Cover(i);
    }

    [Test]
    public void ByALitLamp_AnUnseenSpotAheadOrAside_IsLookedBehindFirst_NotOneBehind_NorAwayFromLamps()
    {
        var map = Square();
        CoverWithin(map, new Vector3(5, 0, 5), 40f);
        int aside = map.CellAt(new Vector3(15, 0, 25)), behind = map.CellAt(new Vector3(-15, 0, 5));
        // Uncover one spot ahead-left and one just behind.
        var fresh = Square();
        for (int i = 0; i < map.Cells.Count; i++) if (map.IsCovered(i) && i != aside && i != behind) fresh.Cover(i);
        var m = Memory(fresh);
        var o = new BotObjectives();
        o.Choose(m, default, new Vector3(-5, 0, 5), 0f);
        var plan = o.Choose(m, default, new Vector3(5, 0, 5), 20f);   // heading +x
        Assert.AreNotEqual(aside, plan.Target, "no lamp reached: no close search");
        // A lit lamp it has been to nearby: it looks behind the spot ahead-left, not the nearer one behind.
        m.SawLamp(0, new Vector3(5, 6, 5), 21f);
        m.ReachLamps(new Vector3(5, 0, 5), 10f);
        var o2 = new BotObjectives();
        o2.Choose(m, default, new Vector3(-5, 0, 5), 22f);
        plan = o2.Choose(m, default, new Vector3(5, 0, 5), 23f);
        Assert.AreEqual(aside, plan.Target, "the spot ahead-left, not the nearer one behind");
        Assert.IsFalse(plan.Ahead);
    }

    [Test]
    public void LookAhead_KeepsOffGroundByItsOldTrail()
    {
        var map = Square();
        var m = Memory(map);
        var o = new BotObjectives();
        // Walked north along x = 25 a while ago, then came round to (5, 5) heading north.
        for (int z = -95; z <= 75; z += 10) o.Choose(m, default, new Vector3(25, 0, z), (z + 95) / 10f);
        o.Choose(m, default, new Vector3(5, 0, -5), 40f);
        // The way straight on is looked over; to both sides it is open, the right one by the old trail.
        for (int i = 0; i < map.Cells.Count; i++) if (Mathf.Abs(map.Cells[i].x - 5f) <= 10f) map.Cover(i);
        CoverWithin(map, new Vector3(5, 0, 5), 40f);
        var plan = o.Choose(m, default, new Vector3(5, 0, 5), 41f);
        Assert.IsTrue(plan.Ahead);
        Assert.Less(plan.Goal.x, 5f, "the side away from where it walked before");
    }

    [Test]
    public void Danger_BlocksGoalsWhoseWayPassesIt_NotWaysLeadingAway()
    {
        var m = Memory();
        var o = new BotObjectives();
        o.Avoid(new Vector3(50, 0, 5), 50f, 100f);
        m.SawCandle(1, new Vector3(130, 0, 5), 0f);    // beyond the Stalker
        m.SawCandle(2, new Vector3(-30, 0, -200), 0f); // farther, but the other way
        Assert.AreEqual(2, o.Choose(m, default, new Vector3(-30, 0, 5), 1f).Target, "not past the Stalker");
        Assert.AreEqual(1, o.Choose(m, default, new Vector3(-30, 0, 5), 101f).Target, "later: the nearer one");
        // Inside the area: a way out is fine, a way closer in is not.
        Assert.IsFalse(o.Blocked(new Vector3(40, 0, 5), new Vector3(-60, 0, 5)));
        Assert.IsFalse(new BotObjectives().Blocked(new Vector3(40, 0, 5), new Vector3(60, 0, 5)), "no danger set");
        o.Choose(m, default, new Vector3(40, 0, 5), 2f);
        Assert.IsTrue(o.Blocked(new Vector3(40, 0, 5), new Vector3(60, 0, 5)));
    }

    [Test]
    public void AShapeGlimpsedInTheDark_IsLitUpAndLookedAt_ThenLeftAlone()
    {
        var m = Memory();
        var o = new BotObjectives();
        Vector3 truck = new Vector3(40, 0, 5);
        m.Glimpsed(truck, 1f);
        var plan = o.Choose(m, default, new Vector3(5, 0, 5), 1f);
        Assert.AreEqual(BotObjectives.Option.Check, plan.Option);
        Assert.AreEqual(BotObjectives.LightWish.On, plan.Light, "light on");
        Assert.IsTrue(plan.HasLook);
        Assert.AreEqual(truck.x, plan.LookAt.x, 0.01f);
        Assert.Greater(plan.Arrive, 50f, "first it stops and looks");
        m.Glimpsed(truck, 3f);
        Assert.Less(o.Choose(m, default, new Vector3(5, 0, 5), 3f).Arrive, 15f, "then it goes closer");
        // Made out: done.
        m.SawTruck(truck);
        Assert.AreNotEqual(BotObjectives.Option.Check, o.Choose(m, default, new Vector3(5, 0, 5), 3.5f).Option);

        // Never made out: given up after checkGlimpseTime, and glimpses are left alone for a while.
        var m2 = Memory();
        var o2 = new BotObjectives();
        for (float now = 0f; now <= o2.checkGlimpseTime + 0.5f; now += 0.5f) { m2.Glimpsed(truck, now); o2.Choose(m2, default, Vector3.zero, now); }
        m2.Glimpsed(truck, 10f);
        Assert.AreNotEqual(BotObjectives.Option.Check, o2.Choose(m2, default, Vector3.zero, 10f).Option);
    }

    [Test]
    public void AfterTheRitual_WithoutTheTruck_ToALightItSaw_NotOtherLandmarks()
    {
        var m = Memory();
        var o = new BotObjectives();
        m.SawLandmark(1, "tent", "building", new Vector3(20, 0, 5), 1f);
        m.SawLandmark(2, "roadLamp", "other", new Vector3(-80, 0, 5), 1f, lit: true);
        var done = new BotSenses.Self { RitualComplete = true };
        var plan = o.Choose(m, done, new Vector3(5, 0, 5), 2f);
        Assert.AreEqual(BotObjectives.Option.Landmark, plan.Option);
        Assert.AreEqual(2, plan.Target, "the light, not the nearer tent");
        m.SawTruck(new Vector3(-90, 0, 5));
        Assert.AreEqual(BotObjectives.Option.Escape, o.Choose(m, done, new Vector3(5, 0, 5), 3f).Option);
    }

    [Test]
    public void WideSearch_AfterTheRitual_KeepsOffTheWayItCame()
    {
        var map = Square();
        var m = Memory(map);
        var o = new BotObjectives();
        // It came down the left side (x = -30) to here, seeing little (no looks: dark).
        for (int z = -95; z <= 95; z += 10) o.Choose(m, default, new Vector3(-30, 0, z), (z + 95) / 10f);
        Assert.IsTrue(map.IsWalked(map.CellAt(new Vector3(-5, 0, 5))), "within 30 m of where it walked");
        Assert.AreEqual(0, map.CoveredCount, "walked is not seen");
        var done = new BotSenses.Self { RitualComplete = true };
        var plan = o.Choose(m, done, new Vector3(-5, 0, 5), 100f);
        Assert.AreEqual(BotObjectives.Option.Explore, plan.Option);
        Assert.Greater(plan.Goal.x, 0f, "the side it has not walked");
    }
}
