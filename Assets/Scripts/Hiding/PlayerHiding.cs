using UnityEngine;

// The player's hidden state (stage 4e, D31). Added to the Player at runtime by PlayerMovement.Awake.
// Hidden = crouching inside a HidingSpot's footprint with the flashlight off, while the player can move.
// Turning the flashlight on, standing up or leaving the spot ends it; it comes back as soon as all
// conditions hold again. Moving while crouched inside the spot keeps the player hidden.
//
// What hiding does is decided by the senses, not here: StalkerPerception cannot see a hidden player
// unless it watched them hide or is right next to them. Noise is unaffected (crouch steps are still
// heard), and entering a spot makes a small rustle (D22: hiding 8 m).
public class PlayerHiding : MonoBehaviour, IEpisodeReset
{
    [Tooltip("Audible radius (m) of the rustle when hiding in a new spot (D22).")]
    public float hideNoise = 8f;
    [Tooltip("Show the dark vignette while hidden.")]
    public bool showEffect = true;

    PlayerMovement movement;
    FlashlightController flashlight;
    HiddenEffect effect;
    HidingSpot rustledSpot;   // the spot the rustle was made for; cleared when leaving it

    public bool IsHidden { get; private set; }
    // The spot the player stands in, hidden or not; null outside all spots.
    public HidingSpot CurrentSpot { get; private set; }

    // The hiding rule, kept separate so it can be tested.
    public static bool ComputeHidden(bool inSpot, bool crouching, bool flashlightOn, bool canMove)
        => inSpot && crouching && !flashlightOn && canMove;

    void Awake() => movement = GetComponent<PlayerMovement>();

    void Start()
    {
        flashlight = FindAnyObjectByType<FlashlightController>();
        if (showEffect) effect = HiddenEffect.Create();
    }

    void Update()
    {
        bool canMove = movement != null && movement.enabled && !movement.IsFlying;
        CurrentSpot = canMove ? HidingSpotRegistry.SpotAt(movement.FeetPosition) : null;
        if (CurrentSpot == null) rustledSpot = null;

        bool lightOn = flashlight != null && flashlight.IsOn;
        bool crouching = movement != null && movement.IsCrouching;
        bool hidden = ComputeHidden(CurrentSpot != null, crouching, lightOn, canMove);

        if (hidden != IsHidden)
        {
            IsHidden = hidden;
            if (hidden)
            {
                RunLog.Event("player.hidden").Bool("on", true).Str("spot", CurrentSpot.Id).Vec("p_pos", transform.position).Send();
                if (rustledSpot != CurrentSpot)
                {
                    rustledSpot = CurrentSpot;
                    NoiseSystem.Emit(transform.position, hideNoise, NoiseSource.Player, "hide");
                }
            }
            else
            {
                string reason = !canMove ? "disabled" : CurrentSpot == null ? "left_spot" : !crouching ? "stood_up" : lightOn ? "flashlight" : "other";
                RunLog.Event("player.hidden").Bool("on", false).Str("reason", reason).Vec("p_pos", transform.position).Send();
            }
        }

        if (effect != null) effect.Show(IsHidden);
    }

    void OnDisable()
    {
        IsHidden = false;
        CurrentSpot = null;
        if (effect != null) effect.Show(false);
    }

    void OnDestroy()
    {
        if (effect != null) Destroy(effect.gameObject);
    }

    // ---------- Episode reset (stage 5b, D45) ----------

    public int ResetOrder => EpisodeResetOrder.PlayerParts;
    public void CaptureEpisodeStart() { }

    public void ResetForEpisode(EpisodeInfo episode)
    {
        IsHidden = false;
        CurrentSpot = null;
        rustledSpot = null;
        if (effect != null) effect.Show(false);
    }
}
