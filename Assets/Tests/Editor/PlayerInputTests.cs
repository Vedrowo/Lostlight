using NUnit.Framework;
using UnityEngine;

// Roadmap stage 3: the player input layer.
public class PlayerInputTests
{
    [Test]
    public void Scripted_HeldInputsPersist_PressesFireOnce()
    {
        var src = new ScriptedInputSource("bot:test");
        src.Move = new Vector2(0f, 1f);
        src.Sprint = true;
        src.PressFlashlight();
        src.PressInteract();
        src.AddLook(new Vector2(10f, -5f));
        src.AddLook(new Vector2(2f, 1f));

        var first = src.ReadFrame();
        Assert.AreEqual(new Vector2(0f, 1f), first.Move);
        Assert.IsTrue(first.Sprint);
        Assert.IsTrue(first.FlashlightPressed);
        Assert.IsTrue(first.InteractPressed);
        Assert.AreEqual(new Vector2(12f, -4f), first.Look, "look turns accumulate until read");

        var second = src.ReadFrame();
        Assert.AreEqual(new Vector2(0f, 1f), second.Move, "held input stays");
        Assert.IsTrue(second.Sprint, "held input stays");
        Assert.IsFalse(second.FlashlightPressed, "a press lasts one frame");
        Assert.IsFalse(second.InteractPressed, "a press lasts one frame");
        Assert.AreEqual(Vector2.zero, second.Look, "a look turn applies once");
    }

    [Test]
    public void Scripted_MoveIsClampedLikeKeyboardAxes()
    {
        var src = new ScriptedInputSource();
        src.Move = new Vector2(3f, -7f);
        Assert.AreEqual(new Vector2(1f, -1f), src.ReadFrame().Move);

        src.Move = new Vector2(1f, 1f);
        Assert.AreEqual(new Vector2(1f, 1f), src.ReadFrame().Move, "diagonals are not shortened, as with keys");
    }

    [Test]
    public void Scripted_ClearReleasesEverything()
    {
        var src = new ScriptedInputSource();
        src.Move = Vector2.one;
        src.Crouch = src.Jump = src.Sprint = true;
        src.PressInteract();
        src.Clear();
        var f = src.ReadFrame();
        Assert.AreEqual(default(PlayerInputFrame), f);
    }

    [Test]
    public void Keyboard_DefaultBindingsMatchThePreviousOnes()
    {
        var kb = new KeyboardMouseInputSource();
        Assert.AreEqual("human", kb.Kind);
        Assert.AreEqual("<Keyboard>/space", kb.jumpBinding);
        Assert.AreEqual("<Keyboard>/leftShift", kb.sprintBinding);
        Assert.AreEqual("<Keyboard>/leftCtrl", kb.crouchBinding);
        Assert.AreEqual("<Keyboard>/f", kb.flashlightBinding);
        Assert.AreEqual("<Keyboard>/e", kb.interactBinding);
    }

    [Test]
    public void Keyboard_LookFormulaMatchesLegacy()
    {
        // Legacy: GetAxisRaw("Mouse X") (= delta * 0.1) * deltaTime * sensitivity.
        Vector2 delta = new Vector2(12f, -7f);
        float dt = 0.016f, sx = 200f, sy = 150f;
        Vector2 look = KeyboardMouseInputSource.ToLookDegrees(delta, dt, sx, sy);
        Assert.AreEqual(delta.x * 0.1f * dt * sx, look.x);
        Assert.AreEqual(delta.y * 0.1f * dt * sy, look.y);
    }

    [Test]
    public void Router_DefaultsToKeyboard_AndSwitchesSource()
    {
        var go = new GameObject("TestRouter");
        try
        {
            var router = go.AddComponent<PlayerInputRouter>();
            Assert.AreEqual("human", router.Source.Kind);

            var bot = new ScriptedInputSource("bot:test");
            router.SetSource(bot);
            Assert.AreSame(bot, router.Source);

            router.SetSource(null);
            Assert.AreEqual("human", router.Source.Kind);
        }
        finally
        {
            Object.DestroyImmediate(go);
        }
    }
}
