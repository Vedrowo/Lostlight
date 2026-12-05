using NUnit.Framework;

// Stage 5a (D45): the training mode switch.
public class TrainingModeTests
{
    [TearDown]
    public void TearDown() => TrainingMode.SetForTests(false);

    [Test]
    public void OffByDefault_InTheEditor()
    {
        // The EditMode test runner is not started with -training.
        Assert.IsFalse(TrainingMode.IsOn);
    }

    [Test]
    public void ReportEnd_ReachesTheListener()
    {
        TrainingMode.SetForTests(true);
        string got = null;
        TrainingMode.EpisodeEnded += r => got = r;
        TrainingMode.ReportEnd("died");
        Assert.AreEqual("died", got);
    }

    [Test]
    public void SwitchingOff_DropsListeners()
    {
        TrainingMode.SetForTests(true);
        int calls = 0;
        TrainingMode.EpisodeEnded += r => calls++;
        TrainingMode.SetForTests(false);
        TrainingMode.ReportEnd("escaped");
        Assert.AreEqual(0, calls);
    }
}
