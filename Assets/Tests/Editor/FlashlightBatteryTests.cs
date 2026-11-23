using NUnit.Framework;

// Roadmap stage 4b: flashlight battery rules (D23).
public class FlashlightBatteryTests
{
    const float Dt = 0.02f;

    static int Run(FlashlightBattery b, bool on, float seconds, out bool ranOut)
    {
        ranOut = false;
        int steps = UnityEngine.Mathf.RoundToInt(seconds / Dt);
        for (int i = 0; i < steps; i++)
        {
            if (b.Tick(on, Dt))
            {
                ranOut = true;
                return i + 1;
            }
        }
        return steps;
    }

    [Test]
    public void StartsFull_AndCanTurnOn()
    {
        var b = new FlashlightBattery();
        Assert.AreEqual(100f, b.Percent);
        Assert.IsTrue(b.CanTurnOn);
    }

    [Test]
    public void FullChargeLastsThirtySeconds()
    {
        var b = new FlashlightBattery();
        Run(b, true, 29.9f, out bool early);
        Assert.IsFalse(early, "not empty before 30 s");
        Assert.Greater(b.Percent, 0f);

        Run(b, true, 0.2f, out bool ranOut);
        Assert.IsTrue(ranOut, "runs out at 30 s");
        Assert.AreEqual(0f, b.Percent);
    }

    [Test]
    public void RanOutIsReportedOnce()
    {
        var b = new FlashlightBattery();
        b.SetPercent(0.01f);
        Assert.IsTrue(b.Tick(true, Dt));
        Assert.IsFalse(b.Tick(true, Dt), "already empty");
    }

    [Test]
    public void RechargesThreePercentPerSecondWhileOff_CappedAtFull()
    {
        var b = new FlashlightBattery();
        b.SetPercent(0f);
        Run(b, false, 5f, out _);
        Assert.AreEqual(15f, b.Percent, 0.01f);

        Run(b, false, 60f, out _);
        Assert.AreEqual(100f, b.Percent);
    }

    [Test]
    public void SwitchOnThresholdIsTwentyPercent()
    {
        var b = new FlashlightBattery();
        b.SetPercent(19.9f);
        Assert.IsFalse(b.CanTurnOn);
        b.SetPercent(20f);
        Assert.IsTrue(b.CanTurnOn);

        // From empty it takes about 6.7 s of recharging to be usable again.
        b.SetPercent(0f);
        Run(b, false, 6.6f, out _);
        Assert.IsFalse(b.CanTurnOn);
        Run(b, false, 0.1f, out _);
        Assert.IsTrue(b.CanTurnOn);
    }

    [Test]
    public void LightOnDoesNotRecharge()
    {
        var b = new FlashlightBattery();
        b.SetPercent(50f);
        Run(b, true, 3f, out _);
        Assert.AreEqual(40f, b.Percent, 0.01f);
    }
}
