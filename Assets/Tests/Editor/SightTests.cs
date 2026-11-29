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
    public void Flashlight_CountsOnTheBodysEdge_NotOnlyItsCentre()
    {
        // D38: a 58 degree spot (the scene's flashlight) aimed 33 degrees beside a body part 1.5 m away,
        // 0.4 m wide: the centre is outside the cone (29 degrees), but the beam reaches its edge (15 degrees).
        Vector3 light = new Vector3(0f, 1.7f, 0f);
        Vector3 part = light + Quaternion.Euler(0f, 33f, 0f) * Vector3.forward * 1.5f;
        Assert.IsFalse(StalkerPerception.BeamOn(light, Vector3.forward, 58f, 25f, part, 0), "the centre alone is outside the cone");
        Assert.IsTrue(StalkerPerception.BeamOn(light, Vector3.forward, 58f, 25f, part, 0, 0.4f), "the body's edge is in it");
        // Far away the same width adds almost nothing: 33 degrees off at 20 m still misses.
        Vector3 far = light + Quaternion.Euler(0f, 33f, 0f) * Vector3.forward * 20f;
        Assert.IsFalse(StalkerPerception.BeamOn(light, Vector3.forward, 58f, 25f, far, 0, 0.4f), "far away it still has to be aimed");
    }

    [Test]
    public void Flashlight_UpClose_CountsOnTheFaceOfTheTallModel()
    {
        // Owner's run log 20261127-183915: 3 m away, aiming 60 degrees up at the face of a 6.5 m model.
        // Body points only up to the 2.6 m eye height missed; the whole model counts.
        Vector3 light = new Vector3(0f, 1.6f, 0f);
        Vector3 aim = Quaternion.Euler(-60f, 0f, 0f) * Vector3.forward;
        Vector3 feet = new Vector3(0f, 0f, 3f);
        Assert.IsFalse(StalkerPerception.BeamOnBody(light, aim, 58f, 25f, feet, 2.6f, 0.39f, 0), "up to the eye height only");
        Assert.IsTrue(StalkerPerception.BeamOnBody(light, aim, 58f, 25f, feet, 6.5f, 0.39f, 0), "the whole visible model");
        Assert.IsFalse(StalkerPerception.BeamOnBody(light, Vector3.down, 58f, 25f, feet, 6.5f, 0.39f, 0), "at the ground it still misses");
    }

    [Test]
    public void Flashlight_OnlyBlindsWhenItFacesTheLight()
    {
        // Owner's play-test 2026-11-28: it was blinded from behind. 150 degrees full width: within 75 to either side.
        Vector3 body = Vector3.zero, light = new Vector3(0f, 1.7f, 10f);
        Assert.IsTrue(StalkerPerception.FacesLight(body, Vector3.forward, light, 150f), "facing the player");
        Assert.IsTrue(StalkerPerception.FacesLight(body, Quaternion.Euler(0f, 70f, 0f) * Vector3.forward, light, 150f), "turned 70 degrees");
        Assert.IsFalse(StalkerPerception.FacesLight(body, Quaternion.Euler(0f, 90f, 0f) * Vector3.forward, light, 150f), "side on");
        Assert.IsFalse(StalkerPerception.FacesLight(body, Vector3.back, light, 150f), "its back to the player");
    }

    [Test]
    public void CloseUp_TheHighEyeLooksOverTheRock()
    {
        // Crouched behind the rock, but the Stalker stands right at its other side: its 4 m eye looks down over it.
        Vector3 closeEye = new Vector3(0f, 4f, 9f);
        Assert.IsTrue(StalkerPerception.BodyVisible(closeEye, new Vector3(0f, 1.1f, 12f), new Vector3(0f, 0.6f, 12f), Mask));
    }
}
