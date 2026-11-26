using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

// Roadmap stage 4g: zone-based patrol (D27).
public class PatrolTests
{
    readonly List<GameObject> created = new List<GameObject>();

    Zone MakeZone(string id, Vector3 centre, float size)
    {
        var go = new GameObject(id);
        created.Add(go);
        go.transform.position = centre;
        go.transform.localScale = new Vector3(size, 10f, size);
        var z = go.AddComponent<Zone>();
        z.zoneId = id;
        return z;
    }

    Transform MakePoint(string name, Vector3 pos)
    {
        var go = new GameObject(name);
        created.Add(go);
        go.transform.position = pos;
        return go.transform;
    }

    [TearDown]
    public void TearDown()
    {
        foreach (var go in created) if (go != null) Object.DestroyImmediate(go);
        created.Clear();
    }

    [Test]
    public void Areas_GroupPointsByZone_OutsidePointsJoinTheNearest()
    {
        var a = MakeZone("a", new Vector3(0f, 0f, 0f), 100f);
        var b = MakeZone("b", new Vector3(200f, 0f, 0f), 100f);
        var p1 = MakePoint("p1", new Vector3(10f, 0f, 0f));
        var p2 = MakePoint("p2", new Vector3(190f, 0f, 0f));
        var p3 = MakePoint("p3", new Vector3(270f, 0f, 0f)); // outside both, nearer b

        var areas = StalkerPatrol.BuildAreas(new[] { p1, p2, p3, null }, new[] { b, a });
        Assert.AreEqual(2, areas.Count);
        Assert.AreEqual("a", areas[0].Id, "sorted by id");
        CollectionAssert.AreEqual(new[] { p1 }, areas[0].Points);
        CollectionAssert.AreEqual(new[] { p2, p3 }, areas[1].Points);
        Assert.AreSame(areas[1], StalkerPatrol.AreaAt(areas, new Vector3(220f, 0f, 30f)));
        Assert.IsNull(StalkerPatrol.AreaAt(areas, new Vector3(500f, 0f, 0f)));
    }

    [Test]
    public void Areas_WithoutZones_AreSinglePoints()
    {
        var p1 = MakePoint("p1", new Vector3(0f, 0f, 0f));
        var p2 = MakePoint("p2", new Vector3(50f, 0f, 0f));
        var areas = StalkerPatrol.BuildAreas(new[] { p1, p2 }, new List<Zone>());
        Assert.AreEqual(2, areas.Count);
        Assert.AreEqual("p2", areas[1].Id);
        Assert.AreSame(areas[1], StalkerPatrol.AreaAt(areas, new Vector3(45f, 0f, 0f)));
    }

    [Test]
    public void ChooseNext_PrefersNeverChecked_ThenOldest_AndSkipsTheCurrent()
    {
        var near = new PatrolArea { Id = "near", Points = { MakePoint("n", new Vector3(10f, 0f, 0f)) } };
        var mid = new PatrolArea { Id = "mid", Points = { MakePoint("m", new Vector3(100f, 0f, 0f)) } };
        var far = new PatrolArea { Id = "far", Points = { MakePoint("f", new Vector3(400f, 0f, 0f)) } };
        var areas = new List<PatrolArea> { far, mid, near };
        var times = new Dictionary<string, float>();
        System.Func<string, float> last = id => times.TryGetValue(id, out float t) ? t : float.NegativeInfinity;

        // Nothing checked, one choice: the nearest.
        Assert.AreSame(near, StalkerPatrol.ChooseNext(areas, last, Vector3.zero, null, 1, () => 0.5f));
        // The current area is skipped.
        Assert.AreSame(mid, StalkerPatrol.ChooseNext(areas, last, Vector3.zero, near, 1, () => 0.5f));
        // Checked areas go after never-checked ones, the oldest first.
        times["near"] = 50f; times["mid"] = 10f;
        Assert.AreSame(far, StalkerPatrol.ChooseNext(areas, last, Vector3.zero, null, 1, () => 0.5f));
        times["far"] = 30f;
        Assert.AreSame(mid, StalkerPatrol.ChooseNext(areas, last, Vector3.zero, null, 1, () => 0.5f), "mid checked longest ago");
        // With two choices, the random value picks between the two oldest (mid, far), nearer more likely.
        Assert.AreSame(mid, StalkerPatrol.ChooseNext(areas, last, Vector3.zero, null, 2, () => 0f));
        Assert.AreSame(far, StalkerPatrol.ChooseNext(areas, last, Vector3.zero, null, 2, () => 0.99f));
        // A single area is chosen again even if it is the current one.
        Assert.AreSame(near, StalkerPatrol.ChooseNext(new List<PatrolArea> { near }, last, Vector3.zero, near, 3, () => 0.5f));
    }
}
