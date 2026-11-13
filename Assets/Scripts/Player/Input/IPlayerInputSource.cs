// A source of player input: the keyboard and mouse, or code (the Player AI, tests, the trace harness).
// PlayerInputRouter reads the active source exactly once per frame.
public interface IPlayerInputSource
{
    // Who is playing, for the run log: "human", or for example "bot:sneaker".
    string Kind { get; }

    PlayerInputFrame ReadFrame();
}
