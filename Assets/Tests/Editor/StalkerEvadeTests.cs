using NUnit.Framework;
using UnityEngine;

// Stun evade (2026-11-28): lit from beyond the stun range while hunting, it cuts to the side and comes in from the flank.
public class StalkerEvadeTests
{
    [Test]
    public void FlankPoint_IsOutOfTheNarrowBeam()
    {
        // Player at the origin, Stalker 30 m ahead; default values: 12 m to the side, 0.6 of the way out.
        Vector3 player = Vector3.zero, stalker = new Vector3(0f, 0f, 30f);
        Vector3 right = ScriptedStalkerBrain.FlankPoint(player, stalker, 1f, 12f, 0.6f);
        Vector3 left = ScriptedStalkerBrain.FlankPoint(player, stalker, -1f, 12f, 0.6f);
        Assert.AreEqual(12f, right.x, 1e-4f); Assert.AreEqual(18f, right.z, 1e-4f);
        Assert.AreEqual(-12f, left.x, 1e-4f); Assert.AreEqual(18f, left.z, 1e-4f);
        // A beam still aimed where it was (32 degrees full width) no longer covers the flank point.
        Assert.Greater(Vector3.Angle(Vector3.forward, right), 32f * 0.5f);
    }

    [Test]
    public void FlankSide_CutsAwayFromTheBeamsCentre()
    {
        Vector3 player = Vector3.zero, stalker = new Vector3(0f, 0f, 30f);
        // Beam aimed a little to the left of it: it is right of the centre line, so it cuts right.
        Vector3 aimedLeft = Quaternion.Euler(0f, -5f, 0f) * Vector3.forward;
        Assert.AreEqual(1f, ScriptedStalkerBrain.FlankSide(player, stalker, aimedLeft, -1f));
        Vector3 aimedRight = Quaternion.Euler(0f, 5f, 0f) * Vector3.forward;
        Assert.AreEqual(-1f, ScriptedStalkerBrain.FlankSide(player, stalker, aimedRight, 1f));
        // Dead on the centre line: the random side.
        Assert.AreEqual(-1f, ScriptedStalkerBrain.FlankSide(player, stalker, Vector3.forward, -1f));
        Assert.AreEqual(1f, ScriptedStalkerBrain.FlankSide(player, stalker, Vector3.forward, 1f));
    }
}
