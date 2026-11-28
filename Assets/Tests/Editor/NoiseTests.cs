using NUnit.Framework;
using UnityEngine;

// Roadmap stage 4c: noise events and hearing (D22).
public class NoiseTests
{
    static NoiseEvent Noise(Vector3 pos, float radius, NoiseSource source, float time = 0f) =>
        new NoiseEvent { Position = pos, Radius = radius, Source = source, Kind = "test", Time = time };

    static NoiseHearing Ears(Vector3 ear, LayerMask occluders, float sensitivity = 1f,
                             NoiseSource listenFor = NoiseSource.Player) =>
        new NoiseHearing(() => ear, () => occluders, () => sensitivity, listenFor);

    [Test]
    public void Audibility_Radius_Cover_Sensitivity()
    {
        Assert.IsTrue(NoiseSystem.IsAudible(15f, 14.9f, false, 1f), "walk step heard inside 15 m");
        Assert.IsFalse(NoiseSystem.IsAudible(15f, 15.1f, false, 1f), "not beyond 15 m");
        Assert.IsTrue(NoiseSystem.IsAudible(15f, 7.4f, true, 1f), "cover halves the radius");
        Assert.IsFalse(NoiseSystem.IsAudible(15f, 7.6f, true, 1f));
        Assert.IsTrue(NoiseSystem.IsAudible(15f, 29f, false, 2f), "sensitivity scales the radius");
    }

    [Test]
    public void Hearing_FiltersSource_AndReadsOnce()
    {
        var ears = Ears(Vector3.zero, 0);
        ears.OnNoise(Noise(new Vector3(10f, 0f, 0f), 15f, NoiseSource.Stalker));
        Assert.IsFalse(ears.TryConsume(0f, 0.5f, out _), "the Stalker does not hear its own noises");

        ears.OnNoise(Noise(new Vector3(10f, 0f, 0f), 15f, NoiseSource.Player));
        Assert.IsTrue(ears.TryConsume(0f, 0.5f, out var heard));
        Assert.AreEqual(10f, heard.Distance, 0.001f);
        Assert.IsFalse(heard.Occluded);
        Assert.IsFalse(ears.TryConsume(0f, 0.5f, out _), "a noise is read once");
    }

    [Test]
    public void Hearing_IgnoresTooFar_AndTooOld()
    {
        var ears = Ears(Vector3.zero, 0);
        ears.OnNoise(Noise(new Vector3(20f, 0f, 0f), 15f, NoiseSource.Player));
        Assert.IsFalse(ears.TryConsume(0f, 0.5f, out _), "20 m away, 15 m radius");

        ears.OnNoise(Noise(new Vector3(4f, 0f, 0f), 5f, NoiseSource.Player, time: 1f));
        Assert.IsFalse(ears.TryConsume(2f, 0.5f, out _), "older than 0.5 s when read");
    }

    [Test]
    public void Hearing_KeepsTheLatestNoise()
    {
        var ears = Ears(Vector3.zero, 0);
        ears.OnNoise(Noise(new Vector3(5f, 0f, 0f), 15f, NoiseSource.Player, time: 0f));
        ears.OnNoise(Noise(new Vector3(0f, 0f, 8f), 15f, NoiseSource.Player, time: 0.1f));
        Assert.IsTrue(ears.TryConsume(0.1f, 0.5f, out var heard));
        Assert.AreEqual(new Vector3(0f, 0f, 8f), heard.Noise.Position);
    }

    [Test]
    public void Hearing_WallBetween_HalvesTheRadius()
    {
        const int layer = 7; // VisionObstacle
        var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        try
        {
            wall.layer = layer;
            wall.transform.position = new Vector3(5f, 1f, 0f);
            wall.transform.localScale = new Vector3(0.5f, 10f, 10f);
            Physics.SyncTransforms();

            var ears = Ears(new Vector3(0f, 1f, 0f), 1 << layer);
            // 10 m away behind the wall: a 15 m walk step drops to 7.5 m, so it is not heard...
            ears.OnNoise(Noise(new Vector3(10f, 0.5f, 0f), 15f, NoiseSource.Player));
            Assert.IsFalse(ears.TryConsume(0f, 0.5f, out _), "covered walk step at 10 m");
            // ...but a 35 m sprint step drops to 17.5 m and is heard, marked as through cover.
            ears.OnNoise(Noise(new Vector3(10f, 0.5f, 0f), 35f, NoiseSource.Player));
            Assert.IsTrue(ears.TryConsume(0f, 0.5f, out var heard), "covered sprint step at 10 m");
            Assert.IsTrue(heard.Occluded);

            // A ritual sound (2026-11-28) is not halved: a 15 m candle sound behind the same wall is heard at 10 m.
            var ritual = Noise(new Vector3(10f, 0.5f, 0f), 15f, NoiseSource.Player);
            ritual.IgnoresCover = true;
            ears.OnNoise(ritual);
            Assert.IsTrue(ears.TryConsume(0f, 0.5f, out var heardRitual), "a ritual sound goes through cover");
            Assert.IsFalse(heardRitual.Occluded);
        }
        finally
        {
            Object.DestroyImmediate(wall);
        }
    }

    [Test]
    public void Emit_ReachesListeners()
    {
        var ears = Ears(Vector3.zero, 0);
        ears.StartListening();
        try
        {
            NoiseSystem.Emit(new Vector3(3f, 0f, 0f), 5f, NoiseSource.Player, "footstep_crouch");
            Assert.IsTrue(ears.TryConsume(Time.time, 0.5f, out var heard));
            Assert.AreEqual("footstep_crouch", heard.Noise.Kind);
        }
        finally
        {
            ears.StopListening();
        }
    }
}
