using UnityEngine;
using UnityEngine.InputSystem;

// Human input through Unity's Input System (package com.unity.inputsystem). The only reader of player
// character controls. Actions are defined in code so the bindings live in one versioned place and
// can later be rebound (InputActionRebindingExtensions) without touching any player script.
//
// Bindings and values reproduce the legacy Input Manager setup used before (ProjectSettings/InputManager.asset):
//   Move  - WASD and arrow keys, raw -1/0/1 per axis (like GetAxisRaw), plus gamepad left stick
//           (the legacy axes also read joystick 1 with a 0.19 dead zone)
//   Look  - mouse delta * 0.1 (the legacy "Mouse X/Y" axis sensitivity) * frame time * GameSettings sensitivity
//   Sprint LeftShift, Crouch LeftCtrl, Jump Space (held), Flashlight F, Interact E (pressed this frame)
[System.Serializable]
public class KeyboardMouseInputSource : IPlayerInputSource
{
    // Scale the legacy "Mouse X"/"Mouse Y" axes applied to raw mouse movement. If mouse look feels
    // different from before, measure the real factor with Lostlight > Input > Measure Legacy Mouse Scale.
    public const float LegacyMouseAxisScale = 0.1f;

    // Input System binding paths. Defaults match the previous legacy key bindings.
    public string jumpBinding = "<Keyboard>/space";
    public string sprintBinding = "<Keyboard>/leftShift";
    public string crouchBinding = "<Keyboard>/leftCtrl";
    public string flashlightBinding = "<Keyboard>/f";
    public string interactBinding = "<Keyboard>/e";

    [System.NonSerialized] InputActionMap map;
    [System.NonSerialized] InputAction move, look, sprint, crouch, jump, flashlight, interact;

    public string Kind => "human";

    public void Enable()
    {
        EnsureActions();
        map.Enable();
    }

    public void Disable()
    {
        map?.Disable();
    }

    public PlayerInputFrame ReadFrame()
    {
        Enable();
        if (GameSettings.Instance == null && Application.isPlaying) GameSettings.EnsureExists();
        var settings = GameSettings.Instance; // only null outside Play mode (tests)

        var f = new PlayerInputFrame();
        f.Move = move.ReadValue<Vector2>();
        f.Look = ToLookDegrees(look.ReadValue<Vector2>(), Time.deltaTime,
            settings != null ? settings.mouseSensitivityX : 0f,
            settings != null ? settings.mouseSensitivityY : 0f);

        f.Sprint = sprint.IsPressed();
        f.Crouch = crouch.IsPressed();
        f.Jump = jump.IsPressed();
        f.FlashlightPressed = flashlight.WasPressedThisFrame();
        f.InteractPressed = interact.WasPressedThisFrame();
        return f;
    }

    // Same formula PlayerCam used before stage 3: legacy mouse axis (delta * 0.1) * frame time * sensitivity.
    // Note: multiplying a per-frame mouse delta by frame time makes look speed depend on frame rate.
    // Kept to preserve the current feel; changing it is a gameplay decision.
    public static Vector2 ToLookDegrees(Vector2 mouseDelta, float deltaTime, float sensitivityX, float sensitivityY)
    {
        float mouseX = mouseDelta.x * LegacyMouseAxisScale * deltaTime * sensitivityX;
        float mouseY = mouseDelta.y * LegacyMouseAxisScale * deltaTime * sensitivityY;
        return new Vector2(mouseX, mouseY);
    }

    void EnsureActions()
    {
        if (map != null) return;

        map = new InputActionMap("Player");

        move = map.AddAction("Move", InputActionType.Value, expectedControlLayout: "Vector2");
        // mode=1 (Digital): each axis is -1, 0 or 1 without normalizing diagonals, like GetAxisRaw.
        move.AddCompositeBinding("2DVector(mode=1)")
            .With("Up", "<Keyboard>/w").With("Up", "<Keyboard>/upArrow")
            .With("Down", "<Keyboard>/s").With("Down", "<Keyboard>/downArrow")
            .With("Left", "<Keyboard>/a").With("Left", "<Keyboard>/leftArrow")
            .With("Right", "<Keyboard>/d").With("Right", "<Keyboard>/rightArrow");
        move.AddBinding("<Gamepad>/leftStick").WithProcessor("stickDeadzone(min=0.19,max=1)");

        // Value action: returns to zero when the mouse stops (delta resets every frame).
        look = map.AddAction("Look", InputActionType.Value, "<Mouse>/delta", expectedControlLayout: "Vector2");

        sprint = map.AddAction("Sprint", InputActionType.Button, sprintBinding);
        crouch = map.AddAction("Crouch", InputActionType.Button, crouchBinding);
        jump = map.AddAction("Jump", InputActionType.Button, jumpBinding);
        flashlight = map.AddAction("Flashlight", InputActionType.Button, flashlightBinding);
        interact = map.AddAction("Interact", InputActionType.Button, interactBinding);
    }
}
