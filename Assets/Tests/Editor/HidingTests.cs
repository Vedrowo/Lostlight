using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

// Roadmap stage 4e: hiding spots (D31).
public class HidingTests
{
    readonly List<GameObject> created = new List<GameObject>();

    // A 4 x 2 x 4 m cube "bush" centred at the position; with footprintScale 0.5 the inside is 2 x 2 m.
    HidingSpot MakeSpot(string id, Vector3 position)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Object.DestroyImmediate(go.GetComponent<Collider>());
        created.Add(go);
        go.name = id;
        go.transform.position = position;
        go.transform.localScale = new Vector3(4f, 2f, 4f);
        var spot = go.AddComponent<HidingSpot>();
        spot.spotId = id;
        spot.footprintScale = 0.5f;
        spot.RecalculateFootprint();
        return spot;
    }

    [TearDown]
    public void TearDown()
    {
        foreach (var go in created) if (go != null) Object.DestroyImmediate(go);
        created.Clear();
    }

    [Test]
    public void Hidden_OnlyWhenAllConditionsHold()
    {
        Assert.IsTrue(PlayerHiding.ComputeHidden(inSpot: true, crouching: true, flashlightOn: false, canMove: true));
        Assert.IsFalse(PlayerHiding.ComputeHidden(false, true, false, true), "outside a spot");
        Assert.IsFalse(PlayerHiding.ComputeHidden(true, false, false, true), "standing");
        Assert.IsFalse(PlayerHiding.ComputeHidden(true, true, true, true), "flashlight on");
        Assert.IsFalse(PlayerHiding.ComputeHidden(true, true, false, false), "movement disabled");
    }

    [Test]
    public void Contains_UsesTheShrunkFootprint()
    {
        var spot = MakeSpot("a", new Vector3(10f, 1f, 20f)); // renderer bounds y 0..2
        Assert.IsTrue(spot.Contains(new Vector3(10.9f, 0.1f, 20.9f)), "inside the middle 2 x 2 m");
        Assert.IsFalse(spot.Contains(new Vector3(11.5f, 0.1f, 20f)), "inside the renderer but outside the footprint");
        Assert.IsTrue(spot.Contains(new Vector3(10f, -0.9f, 20f)), "feet up to 1 m below the renderer");
        Assert.IsFalse(spot.Contains(new Vector3(10f, -1.5f, 20f)), "far below");
        Assert.IsFalse(spot.Contains(new Vector3(10f, 2.5f, 20f)), "above");
    }

    [Test]
    public void FlatDistance_IsZeroInsideAndHorizontalOutside()
    {
        var spot = MakeSpot("a", new Vector3(0f, 1f, 0f));
        Assert.AreEqual(0f, spot.FlatDistance(new Vector3(0.5f, 50f, -0.5f)), 1e-4f);
        Assert.AreEqual(2f, spot.FlatDistance(new Vector3(3f, 0f, 0f)), 1e-4f);
    }

    [Test]
    public void Registry_FindsTheSpotAtAPoint()
    {
        var a = MakeSpot("a", new Vector3(0f, 1f, 0f));
        var b = MakeSpot("b", new Vector3(30f, 1f, 0f));
        Assert.AreSame(a, HidingSpotRegistry.SpotAt(new Vector3(0f, 0.1f, 0f)));
        Assert.AreSame(b, HidingSpotRegistry.SpotAt(new Vector3(30f, 0.1f, 0f)));
        Assert.IsNull(HidingSpotRegistry.SpotAt(new Vector3(15f, 0.1f, 0f)));
    }
}
