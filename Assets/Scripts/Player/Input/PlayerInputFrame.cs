using UnityEngine;

// Everything a player can do with the character in one frame. Human and bot input produce the same
// structure, so the player scripts cannot tell (or care) who is playing.
// It contains actions only, never information about the game world.
public struct PlayerInputFrame
{
    // Held inputs.
    public Vector2 Move;        // x = strafe right, y = forward; each -1..1, relative to where the player faces
    public Vector2 Look;        // degrees to turn this frame: x = yaw right, y = pitch up
    public bool Sprint;
    public bool Crouch;
    public bool Jump;

    // Presses: true only in the frame the button goes down.
    public bool FlashlightPressed;
    public bool InteractPressed;
}
