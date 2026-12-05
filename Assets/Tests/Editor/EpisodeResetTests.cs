using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

// Stage 5b (D45): the episode clock and the field snapshot used by in-place resets.
public class EpisodeResetTests
{
    [TearDown]
    public void TearDown() => EpisodeClock.Clear();

    [Test]
    public void Clock_IsGameTime_UntilRestarted()
    {
        EpisodeClock.Clear();
        Assert.AreEqual(Time.time, EpisodeClock.Now);
    }

    [Test]
    public void Clock_Hold_OverridesTheReading()
    {
        EpisodeClock.Hold(5.0);
        Assert.AreEqual(5f, EpisodeClock.Now);
        EpisodeClock.Release();
        Assert.AreEqual(Time.time, EpisodeClock.Now);
    }

    [Test]
    public void Clock_Restart_ReadsTheGivenTimeNow()
    {
        EpisodeClock.Restart(0.02, 0.0);
        Assert.AreEqual(0.02f, EpisodeClock.Now, 1e-6f);   // EditMode: the frame-time reading
    }

    class Sample
    {
        public int count = 1;
        float timer = 2f;
        bool flag;
        string label = "start";
        Vector3 point = Vector3.one;
        public List<int> items = new List<int>();

        public float Timer => timer;
        public bool Flag => flag;
        public string Label => label;
        public Vector3 Point => point;
        public void Change() { count = 9; timer = 99f; flag = true; label = "changed"; point = Vector3.zero; items.Add(5); }
    }

    [Test]
    public void Snapshot_PutsValueFieldsBack()
    {
        var s = new Sample();
        var snap = EpisodeSnapshot.Take(s, nameof(Sample.items));
        s.Change();
        snap.Restore(s);
        Assert.AreEqual(1, s.count);
        Assert.AreEqual(2f, s.Timer);
        Assert.IsFalse(s.Flag);
        Assert.AreEqual("start", s.Label);
        Assert.AreEqual(Vector3.one, s.Point);
    }

    [Test]
    public void Snapshot_LeavesHandledFieldsAlone()
    {
        var s = new Sample();
        var snap = EpisodeSnapshot.Take(s, nameof(Sample.items));
        s.Change();
        snap.Restore(s);
        Assert.AreEqual(1, s.items.Count);   // the owner resets it, not the snapshot
    }

    [Test]
    public void Snapshot_ReportsAnObjectFieldItCannotRestore()
    {
        LogAssert.Expect(LogType.Error, new Regex("Sample.items"));
        EpisodeSnapshot.Take(new Sample());
    }
}
