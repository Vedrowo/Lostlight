using NUnit.Framework;
using UnityEngine;

// D33: the Stalker's sight looks at the player's body (camera and torso), so low cover hides a crouching player.
public class SightTests
{
    GameObject rock;

    [SetUp]
    public void SetUp()
    {
        // A 1.8 m tall, 3 m wide rock standing 10 m in front of the Stalker, on VisionObstacle.
        rock = GameObject.CreatePrimitive(PrimitiveType.Cube);
        rock.layer = LayerMask.NameToLayer("VisionObstacle");
        rock.transform.position = new Vector3(0f, 0.9f, 10f);
        rock.transform.localScale = new Vector3(3f, 1.8f, 1f);
        Physics.SyncTransforms();
    }

    [TearDown]
    public void TearDown() => Object.DestroyImmediate(rock);

    static LayerMask Mask => LayerMask.GetMask("VisionObstacle");
    static readonly Vector3 StalkerEye = new Vector3(0f, 4f, 0f);

    [Test]
    public void CrouchingBehindALowRock_IsHidden_StandingIsSeen()
    {
        // Player 12 m away, right behind the rock. Crouched: camera 1.1 m, torso about 0.6 m.
        Assert.IsFalse(StalkerPerception.BodyVisible(StalkerEye, new Vector3(0f, 1.1f, 12f), new Vector3(0f, 0.6f, 12f), Mask), "crouched behind the rock");
        // Standing: camera 1.7 m. The line to the camera passes over the 1.8 m rock.
        Assert.IsTrue(StalkerPerception.BodyVisible(StalkerEye, new Vector3(0f, 1.7f, 12f), new Vector3(0f, 1.0f, 12f), Mask), "standing behind the rock");
    }

    [Test]
    public void OnlyTheTorsoInView_IsStillSeen()
    {
        // Camera hidden behind the rock, torso point past the rock's edge.
        Assert.IsTrue(StalkerPerception.BodyVisible(StalkerEye, new Vector3(0f, 1.1f, 12f), new Vector3(3f, 0.6f, 12f), Mask));
    }

    [Test]
    public void View_CentralFar_PeripheralNear_BlindBehind()
    {
        // D35 values: central 120 degrees to 100 m, peripheral 240 degrees to 60 m (movement only).
        var C = StalkerPerception.ViewZone.Central; var P = StalkerPerception.ViewZone.Peripheral; var N = StalkerPerception.ViewZone.None;
        Assert.AreEqual(C, StalkerPerception.ViewZoneOf(10f, 95f, 120f, 100f, 240f, 60f), "ahead, far");
        Assert.AreEqual(N, StalkerPerception.ViewZoneOf(10f, 110f, 120f, 100f, 240f, 60f), "ahead, too far");
        Assert.AreEqual(C, StalkerPerception.ViewZoneOf(55f, 30f, 120f, 100f, 240f, 60f), "inside the central cone, near");
        Assert.AreEqual(P, StalkerPerception.ViewZoneOf(100f, 50f, 120f, 100f, 240f, 60f), "to the side, near");
        Assert.AreEqual(N, StalkerPerception.ViewZoneOf(100f, 70f, 120f, 100f, 240f, 60f), "to the side, too far for peripheral view");
        Assert.AreEqual(N, StalkerPerception.ViewZoneOf(150f, 5f, 120f, 100f, 240f, 60f), "behind it");
        Assert.AreEqual(90f, StalkerPerception.FlatAngle(Vector3.forward, new Vector3(1f, -5f, 0f)), 1e-3f, "height is ignored");
    }

    [Test]
    public void Flashlight_CloseUp_HitsTheChest_EvenWhenTheHeadIsOutOfTheBeam()
    {
        // D38: player's light at 1.7 m, pointing level; Stalker 2 m away, head 4 m up, chest 2.2 m up; 50 degree spot.
        Vector3 light = new Vector3(0f, 1.7f, 20f);
        Vector3 fwd = Vector3.forward;
        Vector3 head = new Vector3(0f, 4f, 22f), chest = new Vector3(0f, 2.2f, 22f);
        Assert.IsFalse(StalkerPerception.BeamOn(light, fwd, 50f, 25f, head, 0), "the head is far above the beam");
        Assert.IsTrue(StalkerPerception.BeamOn(light, fwd, 50f, 25f, chest, 0), "the chest is in it");
        Assert.IsFalse(StalkerPerception.BeamOn(light, fwd, 50f, 1.5f, chest, 0), "out of range");
        Assert.IsFalse(StalkerPerception.BeamOn(light, Vector3.back, 50f, 25f, chest, 0), "pointing away");
    }

    [Test]
    public void CloseUp_TheHighEyeLooksOverTheRock()
    {
        // Crouched behind the rock, but the Stalker stands right at its other side: its 4 m eye looks down over it.
        Vector3 closeEye = new Vector3(0f, 4f, 9f);
        Assert.IsTrue(StalkerPerception.BodyVisible(closeEye, new Vector3(0f, 1.1f, 12f), new Vector3(0f, 0.6f, 12f), Mask));
    }
}
