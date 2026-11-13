using UnityEngine;

// Input produced by code: the future Player AI, tests and the trace harness.
// It offers exactly the actions a human has. Held inputs stay set until changed; presses and look
// turns apply to the next frame that is read, then clear, like a key going down once.
// It gives no information about the world; whoever drives it must work that out for itself.
public class ScriptedInputSource : IPlayerInputSource
{
    public string Kind { get; }

    // Held inputs.
    public Vector2 Move;
    public bool Sprint;
    public bool Crouch;
    public bool Jump;

    Vector2 pendingLook;
    bool flashlightPressed;
    bool interactPressed;

    public ScriptedInputSource(string kind = "scripted")
    {
        Kind = kind;
    }

    // Turn the view by this many degrees (x = yaw right, y = pitch up), applied on the next frame.
    public void AddLook(Vector2 degrees) => pendingLook += degrees;

    public void PressFlashlight() => flashlightPressed = true;
    public void PressInteract() => interactPressed = true;

    // Release everything.
    public void Clear()
    {
        Move = Vector2.zero;
        Sprint = Crouch = Jump = false;
        pendingLook = Vector2.zero;
        flashlightPressed = interactPressed = false;
    }

    public PlayerInputFrame ReadFrame()
    {
        var f = new PlayerInputFrame
        {
            // Each axis -1..1, the same range as the keyboard axes.
            Move = new Vector2(Mathf.Clamp(Move.x, -1f, 1f), Mathf.Clamp(Move.y, -1f, 1f)),
            Look = pendingLook,
            Sprint = Sprint,
            Crouch = Crouch,
            Jump = Jump,
            FlashlightPressed = flashlightPressed,
            InteractPressed = interactPressed
        };
        pendingLook = Vector2.zero;
        flashlightPressed = false;
        interactPressed = false;
        return f;
    }
}
