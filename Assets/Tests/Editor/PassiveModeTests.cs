using System.Reflection;
using NUnit.Framework;
using UnityEngine;

// D34, step M3: Passive mode (stalking from cover).
public class PassiveModeTests
{
    [TearDown]
    public void TearDown() => StalkerCover.SetForTests(new StalkerCover.Cover[0]);

    [Test]
    public void StandPoint_IsRightBehindTheCover_OnTheFarSide()
    {
        var tree = new StalkerCover.Cover { Position = new Vector3(10f, 0f, 0f), Radius = 0.7f, IsTree = true };
        Vector3 p = StalkerCover.StandPoint(tree, Vector3.zero, 0.8f, 0.3f);
        Assert.AreEqual(10f + 0.7f + 0.8f + 0.3f, p.x, 1e-4f, "behind the trunk, away from the player");
        Assert.AreEqual(0f, p.z, 1e-4f);
        // From the other side the stand point flips.
        Vector3 q = StalkerCover.StandPoint(tree, new Vector3(20f, 0f, 0f), 0.8f, 0.3f);
        Assert.Less(q.x, 10f);
    }

    [Test]
    public void PeekPoint_LeavesASightLinePastTheTrunkEdge_AndHidesPartOfTheBody()
    {
        var tree = new StalkerCover.Cover { Position = new Vector3(10f, 0f, 0f), Radius = 0.7f, IsTree = true };
        Vector3 p = StalkerCover.PeekPoint(tree, Vector3.zero, 0.85f, 35f, 1f);
        Assert.Greater(p.x, 10f, "still behind the trunk");
        // Where the line from the player passes the trunk, it is outside the trunk: the Stalker can see out.
        float lateralAtTrunk = Mathf.Abs(p.z) * 10f / p.x;
        Assert.Greater(lateralAtTrunk, 0.7f);
        // Its body (0.6 m radius around that line) is partly behind the trunk.
        Assert.Less(Mathf.Abs(p.z) - 0.6f, 0.7f);
        Vector3 q = StalkerCover.PeekPoint(tree, Vector3.zero, 0.85f, 35f, -1f);
        Assert.AreEqual(-p.z, q.z, 1e-4f, "the other side mirrors it");
    }

    [Test]
    public void OpenGround_IsWhereNoCoverIsNear()
    {
        StalkerCover.SetForTests(new[] { new StalkerCover.Cover { Position = new Vector3(0f, 0f, 0f), Radius = 0.7f, IsTree = true } });
        Assert.IsTrue(StalkerCover.AnyCoverNear(new Vector3(5f, 0f, 0f), 8f));
        Assert.IsFalse(StalkerCover.AnyCoverNear(new Vector3(20f, 0f, 0f), 8f));
    }

    [Test]
    public void Stalking_IsPassive_AndHuntToStalkEndsTheChase()
    {
        if (Object.FindAnyObjectByType<SunlightControl>() != null || Object.FindAnyObjectByType<AudioManager>() != null)
            Assert.Ignore("Run these tests with an empty scene open; SetState would modify scene objects.");

        var gmGo = new GameObject("TestGameManager");
        var gm = gmGo.AddComponent<GameManager>();
        GameManager.Instance = gm;
        var onEnable = typeof(GameManager).GetMethod("OnEnable", BindingFlags.Instance | BindingFlags.NonPublic);
        var onDisable = typeof(GameManager).GetMethod("OnDisable", BindingFlags.Instance | BindingFlags.NonPublic);
        onEnable.Invoke(gm, null);
        var go = new GameObject("TestStalker");
        try
        {
            var stalker = go.AddComponent<StalkerMove>();
            var state = (StalkerState)typeof(StalkerMove).GetProperty("State", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(stalker);

            state.EnterStalk("test");
            Assert.AreEqual("stalking", stalker.ModeName);
            Assert.IsFalse(stalker.IsChasing);
            Assert.AreEqual(GameState.Exploration, gm.currentState, "stalking gives the player no direct sign");
            Assert.That(state.StalkPatience, Is.InRange(stalker.stalkPatienceMin, stalker.stalkPatienceMax));

            // Strike: the hunt starts (chase music), stalking ends.
            var percept = new StalkerPerception.PlayerPercept { CanSee = true };
            state.EnterChase(go.transform, percept);
            Assert.IsFalse(state.IsStalking);
            Assert.AreEqual(GameState.Chased, gm.currentState);

            // Back to stalking: the hunt ends, GameManager restores the state from before it.
            state.HuntToStalk("test");
            Assert.IsTrue(state.IsStalking);
            Assert.AreEqual(GameState.Exploration, gm.currentState);
        }
        finally
        {
            onDisable.Invoke(gm, null);
            if (GameManager.Instance == gm) GameManager.Instance = null;
            Object.DestroyImmediate(go);
            Object.DestroyImmediate(gmGo);
        }
    }
}
