using System.Collections.Generic;
using UnityEngine;

// Base class for anything the player can use with the Interact action (journal, truck, and from
// stage 4 hiding spots, ritual items and the ritual site). PlayerInteractor picks at most one
// interactable per frame: the one in range whose direction is closest to where the player looks.
// Range and view-angle rules are the ones Book and EscapeCar used before (distance from the player's
// body, angle from the camera's forward direction).
public abstract class Interactable : MonoBehaviour
{
    static readonly List<Interactable> all = new List<Interactable>();
    public static IReadOnlyList<Interactable> All => all;

    [Header("Interaction")]
    [Tooltip("Shown while this is the object the player would interact with.")]
    public GameObject promptUI;
    public float maxInteractDistance = 3f;
    public float lookAngle = 30f;

    // Whether the player may use it right now (for example, the truck only once it is unlocked).
    public virtual bool CanInteract => true;

    // Short label for logs, for example "journal" or "truck".
    public abstract string InteractionKind { get; }

    public abstract void Interact(PlayerInteractor interactor);

    protected virtual void OnEnable() => all.Add(this);
    protected virtual void OnDisable()
    {
        all.Remove(this);
        SetFocused(false);
    }

    public virtual void SetFocused(bool focused)
    {
        if (promptUI != null && promptUI.activeSelf != focused)
            promptUI.SetActive(focused);
    }

    // In range and roughly in view; returns the view angle for ranking. Large objects (the ritual
    // circle) override it to accept looking at any part of them.
    public virtual bool IsInReach(Vector3 playerBody, Vector3 cameraPosition, Vector3 cameraForward, out float angle)
    {
        angle = 180f;
        float distance = Vector3.Distance(playerBody, transform.position);
        if (distance > maxInteractDistance) return false;
        Vector3 dir = (transform.position - cameraPosition).normalized;
        angle = Vector3.Angle(cameraForward, dir);
        return angle <= lookAngle;
    }
}
