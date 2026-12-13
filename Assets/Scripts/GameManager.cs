using UnityEngine;

public enum GameState
{
    Exploration,
    Chased,
    StalkerSearching,
    Caught,
    Dragging,
    Blackout,
    GettingUp,
    EscapeSequence,
    Escaped,
    StalkerExorcised   // stage 4f (D32): the ritual removed the Stalker; the truck is unlocked
}

public class GameManager : MonoBehaviour, IEpisodeReset
{
    public bool hasBeenCaught = false;
    public static GameManager Instance;
    public GameState currentState = GameState.Exploration;
    public AudioManager audioManager;

    [Header("Time of Day")]
    [Tooltip("Starting time in Exploration. 17:00 (sun at 15 degrees) is just before the sun starts to set " +
             "(owner, 2026-12-10; was 13). The scene keeps its own value: set it in the Inspector.")]
    public float explorationStartTime = 17f;
    [Tooltip("Maximum time during Exploration — cycle stops here.")]
    public float explorationMaxTime = 24f;
    [Tooltip("Time set when player wakes up after being caught.")]
    public float nightTime = 24f;
    [Tooltip("How long the day-to-night transition takes in seconds.")]
    public float timeTransitionDuration = 3f;

    SunlightControl sunlight;
    bool timeCapped = false;

    // State to return to when the Stalker stops chasing. Formerly StalkerMove.previousState.
    GameState stalkerPreviousState;

    void Awake()
    {
        if (Instance == null) Instance = this;
        else Destroy(gameObject);
    }

    void OnEnable()
    {
        StalkerMove.SignalRaised += HandleStalkerSignal;
    }

    void OnDisable()
    {
        StalkerMove.SignalRaised -= HandleStalkerSignal;
    }

    void OnDestroy()
    {
        if (Instance == this)
            RunLog.EndRun("scene_unloaded");
    }

    // Reproduces exactly the GameState changes StalkerMove used to make directly.
    void HandleStalkerSignal(StalkerMove stalker, StalkerSignal signal)
    {
        if (Instance != this) return;

        // The capture sequence owns the state from the catch until the player is up again: the Stalker's chase
        // and search signals are ignored meanwhile. (Owner's play-test 2026-12-12: it saw the player being
        // dragged, which set Chased mid-drag and saved Dragging as the state to return to; its search then ended
        // during the escape and put the game back in Dragging, so the player crawled at drag speed in the cave.)
        if (InCaptureSequence(currentState) && signal != StalkerSignal.Exorcised) return;

        switch (signal)
        {
            case StalkerSignal.PlayerDetected:
                if (currentState != GameState.Chased)
                {
                    stalkerPreviousState = currentState;
                    SetState(GameState.Chased);
                }
                break;

            case StalkerSignal.ChaseLost:
                // Kept as found: only restores when the state is NOT Chased.
                if (currentState != GameState.Chased)
                    SetState(stalkerPreviousState);
                break;

            case StalkerSignal.SearchEnded:
            case StalkerSignal.StunRecovered:
                SetState(stalkerPreviousState);
                break;

            case StalkerSignal.PlayerCaught:
                hasBeenCaught = true;
                // A chase still running when the player wakes, ending, returns to the escape, not to before the catch.
                stalkerPreviousState = GameState.EscapeSequence;
                SetState(GameState.Caught);
                break;

            case StalkerSignal.Exorcised:
                SetState(GameState.StalkerExorcised);
                break;
        }
    }

    static bool InCaptureSequence(GameState s) =>
        s == GameState.Caught || s == GameState.Dragging || s == GameState.Blackout || s == GameState.GettingUp;

    void Start()
    {
        if (Instance == this)
            RunLog.BeginRun(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);

        sunlight = FindObjectOfType<SunlightControl>();
        if (sunlight != null)
        {
            sunlight.SetTimeOfDay(explorationStartTime);
            sunlight.autoCycle = true;
        }
    }

    void Update()
    {
        if (timeCapped || sunlight == null) return;

        if ((currentState == GameState.Exploration || currentState == GameState.Chased)
            && sunlight.timeOfDay >= explorationMaxTime)
        {
            sunlight.autoCycle = false;
            sunlight.SetTimeOfDay(explorationMaxTime);
            timeCapped = true;
        }
    }

    public void SetState(GameState newState)
    {
        RunLog.Event("game.state")
            .Str("from", currentState.ToString())
            .Str("to", newState.ToString())
            .Send();

        currentState = newState;
        Debug.Log("Game State changed to: " + newState);

        if (sunlight == null)
            sunlight = FindObjectOfType<SunlightControl>();

        if (sunlight != null)
        {
            switch (newState)
            {
                case GameState.Exploration:
                case GameState.Chased:
                    if (!timeCapped)
                        sunlight.autoCycle = true;
                    break;

                case GameState.Caught:
                case GameState.Dragging:
                case GameState.Blackout:
                    // freeze time during capture cinematic
                    sunlight.autoCycle = false;
                    break;

                case GameState.GettingUp:
                    // transition to night as player wakes
                    sunlight.autoCycle = false;
                    sunlight.SetTimeOfDay(nightTime, timeTransitionDuration);
                    break;

                case GameState.EscapeSequence:
                case GameState.Escaped:
                case GameState.StalkerExorcised:
                    break;
            }
        }

        if (AudioManager.Instance != null &&
        (newState == GameState.Exploration ||
        newState == GameState.Chased ||
        newState == GameState.EscapeSequence ||
        newState == GameState.Dragging ||
        newState == GameState.StalkerExorcised))
        {
            AudioManager.Instance.UpdateAmbience(newState);
        }
    }

    public GameState GetState() => currentState;

    // ---------- Episode reset (stage 5b, D45) ----------

    public int ResetOrder => EpisodeResetOrder.Game;
    GameState startState;
    bool startCaught;

    public void CaptureEpisodeStart()
    {
        startState = currentState;
        startCaught = hasBeenCaught;
    }

    // The state, caught flag and clock as Start leaves them. Set directly, as on load (no state change is logged).
    public void ResetForEpisode(EpisodeInfo episode)
    {
        if (Instance != this) return;
        GameState before = currentState;
        currentState = startState;
        hasBeenCaught = startCaught;
        stalkerPreviousState = default;
        timeCapped = false;

        if (sunlight == null) sunlight = FindObjectOfType<SunlightControl>();
        if (sunlight != null)
        {
            sunlight.SetTimeOfDay(explorationStartTime);
            sunlight.autoCycle = true;
        }
        if (before != currentState && AudioManager.Instance != null)
            AudioManager.Instance.UpdateAmbience(currentState);
    }
}
