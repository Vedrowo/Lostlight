using System.Collections;
using UnityEngine;
using TMPro;

// The truck: the escape. Interaction range, view angle and prompt come from Interactable (same
// serialized fields as before stage 4); PlayerInteractor decides when it is used.
public class EscapeCar : Interactable, IEpisodeReset
{
    [Header("Escape Screen")]
    public CanvasGroup escapeCanvasGroup;
    public TextMeshProUGUI escapedText;
    public CanvasGroup creditsCanvasGroup;
    public TextMeshProUGUI creditsText;

    [Header("Timing")]
    public float fadeInDuration = 2f;
    public float holdBeforeCredits = 2.5f;
    public float creditsFadeDuration = 2f;

    [Header("References")]
    [Tooltip("Drag the stalker GameObject here.")]
    public StalkerMove stalker;

    Transform playerBody;
    bool escaped = false;

    public override string InteractionKind => "truck";

    // With a ritual in the scene (stage 4f, D15/D32) the truck is usable once the ritual is complete.
    // Without one (the old MainGame map) the old rule stays: usable once the Stalker has been activated.
    public override bool CanInteract
    {
        get
        {
            if (escaped) return false;
            if (RitualSite.Current != null) return RitualSite.Current.Complete;
            return stalker != null && stalker.activated;
        }
    }

    public override void Interact(PlayerInteractor interactor) => TriggerEscape();

    void Start()
    {
        if (promptUI != null)
            promptUI.SetActive(false);

        var pm = FindObjectOfType<PlayerMovement>();
        if (pm != null) playerBody = pm.transform;

        // auto-find stalker if not assigned in inspector
        if (stalker == null)
            stalker = FindObjectOfType<StalkerMove>();

        if (escapeCanvasGroup != null)
        {
            escapeCanvasGroup.alpha = 0f;
            escapeCanvasGroup.gameObject.SetActive(false);
        }

        if (creditsCanvasGroup != null)
            creditsCanvasGroup.alpha = 0f;

        if (creditsText != null && string.IsNullOrEmpty(creditsText.text))
        {
            creditsText.text =
                "A game by Vedran Gvozderac\n\n" +
                "Made with Unity\n\n" +
                "Thank you for playing";
        }
    }

    void TriggerEscape()
    {
        escaped = true;

        RunLog.Event("player.escaped").Vec("p_pos", playerBody != null ? playerBody.position : transform.position).Send();
        RunLog.SetOutcome("escaped");

        // Training mode (stage 5, D45): the episode ends; no credits and no quit.
        if (TrainingMode.IsOn)
        {
            if (promptUI != null) promptUI.SetActive(false);
            if (GameManager.Instance != null) GameManager.Instance.SetState(GameState.Escaped);
            TrainingMode.ReportEnd("escaped");
            return;
        }

        if (promptUI != null) promptUI.SetActive(false);

        var pm = FindObjectOfType<PlayerMovement>();
        if (pm != null) pm.enabled = false;

        var playerCamComp = FindObjectOfType<PlayerCam>();
        if (playerCamComp != null) playerCamComp.enabled = false;

        var moveCamera = FindObjectOfType<MoveCamera>();
        if (moveCamera != null) moveCamera.enabled = false;

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (GameManager.Instance != null)
            GameManager.Instance.SetState(GameState.Escaped);

        StartCoroutine(EscapeRoutine());
    }

    IEnumerator EscapeRoutine()
    {
        if (escapeCanvasGroup != null)
            escapeCanvasGroup.gameObject.SetActive(true);

        if (creditsCanvasGroup != null)
            creditsCanvasGroup.alpha = 0f;

        yield return FadeCanvasGroup(escapeCanvasGroup, 0f, 1f, fadeInDuration);
        yield return new WaitForSeconds(holdBeforeCredits);
        yield return FadeCanvasGroup(creditsCanvasGroup, 0f, 1f, creditsFadeDuration);

        yield return new WaitForSeconds(5f);

        Time.timeScale = 1f;
        Application.Quit();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#endif
    }

    IEnumerator FadeCanvasGroup(CanvasGroup cg, float from, float to, float duration)
    {
        if (cg == null) yield break;

        float elapsed = 0f;
        cg.alpha = from;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            cg.alpha = Mathf.Lerp(from, to, elapsed / duration);
            yield return null;
        }

        cg.alpha = to;
    }

    // ---------- Episode reset (stage 5b, D45) ----------

    public int ResetOrder => EpisodeResetOrder.Interaction;
    public void CaptureEpisodeStart() { }

    public void ResetForEpisode(EpisodeInfo episode)
    {
        StopAllCoroutines();
        escaped = false;
        if (promptUI != null) promptUI.SetActive(false);
        if (escapeCanvasGroup != null)
        {
            escapeCanvasGroup.alpha = 0f;
            escapeCanvasGroup.gameObject.SetActive(false);
        }
        if (creditsCanvasGroup != null) creditsCanvasGroup.alpha = 0f;
    }
}
