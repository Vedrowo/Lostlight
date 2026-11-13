using UnityEngine;

// Sits on the Player and is the single point where player scripts get their input.
// Reads the active source once per frame, before any other script's Update, so every script sees the
// same input in the same frame. Keyboard and mouse by default; SetSource hands control to code
// (the Player AI) and the player then plays through exactly the same mechanics.
//
// PlayerMovement adds this component at runtime if the Player does not have one, so scenes do not need
// to change. Add it in the Editor only to edit the key bindings.
[DefaultExecutionOrder(-100)]
public class PlayerInputRouter : MonoBehaviour
{
    [SerializeField] KeyboardMouseInputSource keyboard = new KeyboardMouseInputSource();

    IPlayerInputSource overrideSource;

    // The input for the current frame.
    public PlayerInputFrame Current { get; private set; }

    public IPlayerInputSource Source => overrideSource ?? keyboard;

    // Hand control to another source; null returns control to keyboard and mouse.
    public void SetSource(IPlayerInputSource source)
    {
        overrideSource = source;
        Current = default;
        RunLog.Event("player.input_source").Str("kind", Source.Kind).Send();
    }

    void OnEnable()
    {
        keyboard.Enable();
    }

    void OnDisable()
    {
        keyboard.Disable();
    }

    void Update()
    {
        Current = Source.ReadFrame();
    }

    // The router of the player in the loaded scene (there is one player).
    public static PlayerInputRouter Find() => FindAnyObjectByType<PlayerInputRouter>();
}
