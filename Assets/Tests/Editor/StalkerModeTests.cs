using System.Reflection;
using NUnit.Framework;
using UnityEngine;

// D34, step M1: Stalker modes and the move catalogue.
public class StalkerModeTests
{
    GameObject go;
    StalkerMove stalker;
    StalkerState state;

    [SetUp]
    public void SetUp()
    {
        go = new GameObject("TestStalker");
        stalker = go.AddComponent<StalkerMove>();
        state = (StalkerState)typeof(StalkerMove).GetProperty("State", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(stalker);
    }

    [TearDown]
    public void TearDown() => Object.DestroyImmediate(go);

    [Test]
    public void Catalogue_GroupsTheMovesByMode()
    {
        CollectionAssert.AreEquivalent(new[] { StalkerActionKind.Patrol, StalkerActionKind.Investigate, StalkerActionKind.Search, StalkerActionKind.CheckSpot },
                                       StalkerActionCatalogue.AllowedIn(StalkerMode.Neutral));
        CollectionAssert.AreEquivalent(new[] { StalkerActionKind.Follow, StalkerActionKind.Watch, StalkerActionKind.MakeNoise, StalkerActionKind.Withdraw },
                                       StalkerActionCatalogue.AllowedIn(StalkerMode.Passive));
        CollectionAssert.AreEquivalent(new[] { StalkerActionKind.Chase, StalkerActionKind.Attack, StalkerActionKind.SearchLastKnown, StalkerActionKind.CheckSpot, StalkerActionKind.Evade },
                                       StalkerActionCatalogue.AllowedIn(StalkerMode.Active));
        Assert.IsFalse(StalkerActionCatalogue.IsAllowed(StalkerMode.Neutral, StalkerActionKind.Chase));
        Assert.IsFalse(StalkerActionCatalogue.IsAllowed(StalkerMode.Passive, StalkerActionKind.Attack));
        foreach (StalkerMode m in System.Enum.GetValues(typeof(StalkerMode)))
            Assert.IsTrue(StalkerActionCatalogue.IsAllowed(m, StalkerActionKind.None));
        // Every move except None belongs to at least one mode.
        foreach (StalkerActionKind a in System.Enum.GetValues(typeof(StalkerActionKind)))
        {
            if (a == StalkerActionKind.None) continue;
            bool any = false;
            foreach (StalkerMode m in System.Enum.GetValues(typeof(StalkerMode))) any |= StalkerActionCatalogue.IsAllowed(m, a);
            Assert.IsTrue(any, a.ToString());
        }
    }

    [Test]
    public void SetAction_ChangesModeAndMove_AndRefusesMovesOutsideTheMode()
    {
        Assert.AreEqual(StalkerMode.Neutral, stalker.Mode);
        Assert.AreEqual(StalkerActionKind.None, stalker.CurrentAction);

        Assert.IsTrue(state.SetAction(StalkerMode.Active, StalkerActionKind.Chase));
        Assert.AreEqual(StalkerMode.Active, stalker.Mode);
        Assert.AreEqual(StalkerActionKind.Chase, stalker.CurrentAction);

        UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("not allowed"));
        Assert.IsFalse(state.SetAction(StalkerMode.Neutral, StalkerActionKind.Attack));
        Assert.AreEqual(StalkerMode.Active, stalker.Mode, "a refused move changes nothing");
        Assert.AreEqual(StalkerActionKind.Chase, stalker.CurrentAction);
    }

    [Test]
    public void Exorcism_ClearsTheMove()
    {
        state.SetAction(StalkerMode.Active, StalkerActionKind.Chase);
        stalker.Exorcise();
        Assert.AreEqual(StalkerActionKind.None, stalker.CurrentAction);
    }

    [Test]
    public void LogNames_AreSnakeCase()
    {
        Assert.AreEqual("check_spot", StalkerActionCatalogue.LogName(StalkerActionKind.CheckSpot));
        Assert.AreEqual("search_last_known", StalkerActionCatalogue.LogName(StalkerActionKind.SearchLastKnown));
        Assert.AreEqual("patrol", StalkerActionCatalogue.LogName(StalkerActionKind.Patrol));
        Assert.AreEqual("passive", StalkerActionCatalogue.LogName(StalkerMode.Passive));
    }
}
