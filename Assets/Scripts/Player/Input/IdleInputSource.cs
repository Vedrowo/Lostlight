// A player who does nothing (roadmap stage 5c, Documentation/STAGE5_PLAN.md 3.6): the verification case for the
// training loop. Not a Player AI; it only proves that episodes run and end without anyone touching the controls.
public class IdleInputSource : IPlayerInputSource
{
    public string Kind => "idle";
    public PlayerInputFrame ReadFrame() => default;
}
