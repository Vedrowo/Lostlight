using NUnit.Framework;
using UnityEngine;

// D47: a guide lamp is lit only while its candle is in the run and waiting at its spot.
public class GuideLampTests
{
    GameObject candleObject, slot;

    [TearDown]
    public void TearDown()
    {
        if (candleObject != null) Object.DestroyImmediate(candleObject);
        if (slot != null) Object.DestroyImmediate(slot);
    }

    RitualCandle MakeCandle()
    {
        candleObject = new GameObject("Candle");
        return candleObject.AddComponent<RitualCandle>();
    }

    [Test]
    public void Lit_WhileTheCandleWaitsAtItsSpot()
    {
        Assert.IsTrue(GuideLamp.LitFor(MakeCandle()));
    }

    [Test]
    public void Dark_WhenTheCandleIsNotInTheRunOrPickedUp()
    {
        var c = MakeCandle();
        c.gameObject.SetActive(false);   // what the ritual does to both
        Assert.IsFalse(GuideLamp.LitFor(c));
    }

    [Test]
    public void Dark_WhenTheCandleIsPlacedOnTheCircle()
    {
        var c = MakeCandle();
        slot = new GameObject("Slot");
        c.PlaceOn(slot.transform);
        Assert.IsTrue(c.gameObject.activeInHierarchy);
        Assert.IsFalse(GuideLamp.LitFor(c));
    }

    [Test]
    public void Dark_WithoutACandle()
    {
        Assert.IsFalse(GuideLamp.LitFor(null));
    }

    [Test]
    public void GlowingParts_AreTheRenderersWhoseMaterialsAllHaveEmission()
    {
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        var glow = new Material(shader);
        glow.EnableKeyword("_EMISSION");
        var plain = new Material(shader);
        var lamp = new GameObject("Lamp");
        try
        {
            var flame = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            flame.transform.SetParent(lamp.transform);
            flame.GetComponent<Renderer>().sharedMaterial = glow;
            var body = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            body.transform.SetParent(lamp.transform);
            body.GetComponent<Renderer>().sharedMaterials = new[] { plain, glow };   // the lamp body stays
            var found = GuideLamp.FindGlowRenderers(lamp);
            Assert.AreEqual(1, found.Length);
            Assert.AreSame(flame.GetComponent<Renderer>(), found[0]);
        }
        finally
        {
            Object.DestroyImmediate(lamp);
            Object.DestroyImmediate(glow);
            Object.DestroyImmediate(plain);
        }
    }
}
