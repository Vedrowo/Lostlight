using System.IO;
using NUnit.Framework;
using UnityEngine;

// Roadmap stage 1: the run log writes one valid JSON object per line.
public class RunLogTests
{
    [System.Serializable]
    class Line
    {
        public string run;
        public long seq = -1;
        public float t = -1f;
        public string type;
        public string text;
        public float[] pos;
    }

    [Test]
    public void Run_WritesValidJsonLines()
    {
        bool wasEnabled = RunLog.Enabled;
        RunLog.Enabled = true;
        string path = null;
        try
        {
            RunLog.BeginRun("TestScene");
            Assert.IsTrue(RunLog.IsRunActive, "run should start");
            path = RunLog.FilePath;

            const string tricky = "quote \" backslash \\ newline \n tab \t end";
            RunLog.Event("test.event").Str("text", tricky).Vec("pos", new Vector3(1.5f, -2f, 3.25f)).Send();
            RunLog.SetOutcome("test_outcome");
            RunLog.EndRun("test_done");

            Assert.IsFalse(RunLog.IsRunActive, "run should end");
            Assert.IsTrue(File.Exists(path), "log file should exist");

            string[] lines = File.ReadAllLines(path);
            Assert.AreEqual(3, lines.Length, "run.start, test.event, run.end");

            for (int i = 0; i < lines.Length; i++)
            {
                var parsed = JsonUtility.FromJson<Line>(lines[i]);
                Assert.AreEqual(i, parsed.seq, "sequence numbers are consecutive");
                Assert.IsFalse(string.IsNullOrEmpty(parsed.run));
                Assert.GreaterOrEqual(parsed.t, 0f);
            }

            Assert.AreEqual("run.start", JsonUtility.FromJson<Line>(lines[0]).type);
            var evt = JsonUtility.FromJson<Line>(lines[1]);
            Assert.AreEqual("test.event", evt.type);
            Assert.AreEqual(tricky, evt.text, "strings survive escaping");
            CollectionAssert.AreEqual(new[] { 1.5f, -2f, 3.25f }, evt.pos);
            StringAssert.Contains("\"outcome\":\"test_outcome\"", lines[2]);
            StringAssert.Contains("\"reason\":\"test_done\"", lines[2]);
            StringAssert.Contains("\"lines\":3", lines[2]);
        }
        finally
        {
            if (RunLog.IsRunActive) RunLog.EndRun("test_cleanup");
            RunLog.Enabled = wasEnabled;
            if (path != null && File.Exists(path)) File.Delete(path);
        }
    }

    [Test]
    public void Event_WithoutRun_IsNoOp()
    {
        Assert.IsFalse(RunLog.IsRunActive);
        Assert.DoesNotThrow(() => RunLog.Event("ignored").Str("a", "b").Num("n", 1f).Send());
    }
}
