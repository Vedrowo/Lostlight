using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

// Roadmap stage 4d: zones.
public class ZoneTests
{
    readonly List<GameObject> created = new List<GameObject>();

    Zone Make(string id, Vector3 position, float sizeX, float sizeZ, float yaw = 0f)
    {
        var go = new GameObject(id);
        created.Add(go);
        go.transform.position = position;
        go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        go.transform.localScale = new Vector3(sizeX, 5f, sizeZ);
        var z = go.AddComponent<Zone>();
        z.zoneId = id;
        return z;
    }

    [TearDown]
    public void TearDown()
    {
        foreach (var go in created) if (go != null) Object.DestroyImmediate(go);
        created.Clear();
    }

    [Test]
    public void Contains_IgnoresHeight()
    {
        var z = Make("a", new Vector3(10f, 0f, 20f), 20f, 10f);
        Assert.IsTrue(z.Contains(new Vector3(19.9f, 500f, 24.9f)), "inside the footprint, far above");
        Assert.IsFalse(z.Contains(new Vector3(20.1f, 0f, 20f)), "just outside in x");
        Assert.IsFalse(z.Contains(new Vector3(10f, 0f, 25.1f)), "just outside in z");
    }

    [Test]
    public void Contains_FollowsRotationAroundY()
    {
        // 20 m along local x, 10 m along local z, turned 90 degrees: 10 m wide in world x, 20 m in world z.
        var z = Make("r", Vector3.zero, 20f, 10f, yaw: 90f);
        Assert.IsTrue(z.Contains(new Vector3(0f, 0f, 9.5f)));
        Assert.IsFalse(z.Contains(new Vector3(9.5f, 0f, 0f)));
    }

    [Test]
    public void FlatDistance_ZeroInside_EdgeDistanceOutside()
    {
        var z = Make("d", Vector3.zero, 10f, 10f);
        Assert.AreEqual(0f, z.FlatDistance(new Vector3(2f, 9f, 2f)));
        Assert.AreEqual(3f, z.FlatDistance(new Vector3(8f, 0f, 0f)), 0.001f);
        Assert.AreEqual(5f, z.FlatDistance(new Vector3(8f, 0f, 9f)), 0.001f); // 3-4-5 from the corner
    }

    [Test]
    public void ZoneAt_SmallestWins_NoneOutside()
    {
        var big = Make("big", Vector3.zero, 100f, 100f);
        var small = Make("small", new Vector3(10f, 0f, 10f), 10f, 10f);
        var list = new[] { big, small };
        Assert.AreSame(small, ZoneRegistry.ZoneAt(new Vector3(10f, 0f, 10f), list));
        Assert.AreSame(big, ZoneRegistry.ZoneAt(new Vector3(-30f, 0f, 0f), list));
        Assert.IsNull(ZoneRegistry.ZoneAt(new Vector3(80f, 0f, 0f), list));
    }

    [Test]
    public void Nearest_FallsBackToClosestFootprint()
    {
        var a = Make("a", Vector3.zero, 10f, 10f);
        var b = Make("b", new Vector3(50f, 0f, 0f), 10f, 10f);
        var list = new[] { a, b };
        Assert.AreSame(b, ZoneRegistry.Nearest(new Vector3(40f, 0f, 0f), list));
        Assert.AreSame(a, ZoneRegistry.Nearest(new Vector3(1f, 0f, 1f), list));
    }

    [Test]
    public void OverlapShare_MeasuresTheSmallerZone()
    {
        var a = Make("a", Vector3.zero, 20f, 20f);
        var half = Make("half", new Vector3(10f, 0f, 0f), 20f, 20f);  // half of it over 'a'
        var apart = Make("apart", new Vector3(100f, 0f, 0f), 20f, 20f);
        Assert.AreEqual(0.5f, ZoneTools.OverlapShare(a, half), 0.05f);
        Assert.AreEqual(0f, ZoneTools.OverlapShare(a, apart));
    }

    [Test]
    public void EnabledZonesAreRegistered()
    {
        var z = Make("reg", Vector3.zero, 10f, 10f);
        CollectionAssert.Contains((System.Collections.ICollection)ZoneRegistry.All, z);
        Assert.AreEqual("reg", ZoneRegistry.IdAt(Vector3.zero));
        Object.DestroyImmediate(z.gameObject);
        Assert.IsFalse(((System.Collections.Generic.List<Zone>)ZoneRegistry.All).Contains(z));
    }
}
