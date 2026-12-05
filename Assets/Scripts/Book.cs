using UnityEngine;
using TMPro;
using System.Collections;

// The journal. Interaction range, view angle and prompt come from Interactable (same serialized fields
// as before stage 4); PlayerInteractor decides when it is used.
public class Book : Interactable, IEpisodeReset
{
    [Header("Book Content")]
    public CanvasGroup bookCanvas;
    public TextMeshProUGUI bookText;

    [Header("Audio Settings")]
    public AudioSource screamSource; 
    public AudioSource monsterSource;
    private bool hasBeenRead = false;
    public TextMeshProUGUI helpText;

    Transform playerCam;
    Transform playerBody;

    public override string InteractionKind => "journal";

    void Start()
    {
        var playerCamComp = FindObjectOfType<PlayerCam>();
        playerCam = playerCamComp != null ? playerCamComp.transform : Camera.main?.transform;

        var pm = FindObjectOfType<PlayerMovement>();
        if (pm != null) playerBody = pm.transform;
    }

    // Opens the journal, or closes it if it is open.
    public override void Interact(PlayerInteractor interactor)
    {

        if (bookCanvas != null)
            if (bookCanvas.gameObject.activeSelf)
            {
                playerCam.GetComponent<PlayerCam>().enabled = true;
                playerBody.GetComponent<PlayerMovement>().enabled = true;
                bookCanvas.gameObject.SetActive(false);
                RunLog.Event("interact.journal").Bool("open", false).Bool("first_close", !hasBeenRead).Send();
                if (!hasBeenRead && screamSource != null)
                {
                    StartCoroutine(ScreamSequence());
                    hasBeenRead = true;
                }
            }
            else
            {
                playerCam.GetComponent<PlayerCam>().enabled = false;
                playerBody.GetComponent<PlayerMovement>().enabled = false;
                bookCanvas.gameObject.SetActive(true);
                RunLog.Event("interact.journal").Bool("open", true).Send();
            }
        
    }

    IEnumerator ScreamSequence()
    {
        yield return new WaitForSeconds(1.5f);

        if (screamSource != null)
            screamSource.Play();

        yield return new WaitForSeconds(1.0f);
        if (monsterSource != null)
            monsterSource.Play();

        yield return new WaitForSeconds(4.5f);

        if (helpText != null)
        {
            helpText.text = "I need to help them...";
            helpText.gameObject.SetActive(true);

            yield return new WaitForSeconds(3.0f);
            helpText.gameObject.SetActive(false);
        }
    }

    // ---------- Episode reset (stage 5b, D45) ----------

    public int ResetOrder => EpisodeResetOrder.Interaction;
    bool startBookOpen;
    bool startHelpActive;

    public void CaptureEpisodeStart()
    {
        if (bookCanvas != null) startBookOpen = bookCanvas.gameObject.activeSelf;
        if (helpText != null) startHelpActive = helpText.gameObject.activeSelf;
    }

    // Closed and unread. The player's camera and movement switch themselves back on.
    public void ResetForEpisode(EpisodeInfo episode)
    {
        StopAllCoroutines();
        hasBeenRead = false;
        if (bookCanvas != null) bookCanvas.gameObject.SetActive(startBookOpen);
        if (helpText != null) helpText.gameObject.SetActive(startHelpActive);
        if (screamSource != null) screamSource.Stop();
        if (monsterSource != null) monsterSource.Stop();
    }
}
