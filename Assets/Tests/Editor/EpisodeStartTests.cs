using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

// Stage 5c (D45): episode seeds, start presets and the idle player.
public class EpisodeStartTests
{
    [TearDown]
    public void TearDown() => EpisodeStarts.Clear();

    [Test]
    public void Seeds_AreRepeatable_NonNegative_AndDistinct()
    {
        var seen = new HashSet<int>();
        for (int run = 0; run < 5; run++)
            for (int episode = 1; episode <= 200; episode++)
            {
                int s = EpisodeStarts.SeedFor(run, episode);
                Assert.AreEqual(s, EpisodeStarts.SeedFor(run, episode));
                Assert.GreaterOrEqual(s, 0);
                seen.Add(s);
            }
        Assert.AreEqual(1000, seen.Count);
    }

    [Test]
    public void ScenePreset_KeepsTheScenePositions()
    {
        Assert.IsTrue(EpisodeStarts.Choose(EpisodeStarts.Scene, 7));
        Assert.IsFalse(EpisodeStarts.Player.IsSet);
        Assert.IsFalse(EpisodeStarts.Stalker.IsSet);
        Assert.AreEqual(EpisodeStarts.Scene, EpisodeStarts.Preset);
    }

    [Test]
    public void UnknownPreset_FallsBackToTheScene()
    {
        LogAssert.Expect(LogType.Warning, new Regex("unknown preset"));
        Assert.IsFalse(EpisodeStarts.Choose("nonsense", 7));
        Assert.IsFalse(EpisodeStarts.Player.IsSet);
        Assert.AreEqual(EpisodeStarts.Scene, EpisodeStarts.Preset);
    }

    [Test]
    public void IdlePlayer_TouchesNothing()
    {
        var idle = new IdleInputSource();
        Assert.AreEqual("idle", idle.Kind);
        var f = idle.ReadFrame();
        Assert.AreEqual(Vector2.zero, f.Move);
        Assert.AreEqual(Vector2.zero, f.Look);
        Assert.IsFalse(f.Sprint || f.Crouch || f.Jump || f.FlashlightPressed || f.InteractPressed);
    }
}
