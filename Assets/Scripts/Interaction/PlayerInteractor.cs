using System.Collections.Generic;
using UnityEngine;

// On the Player (added at runtime by PlayerMovement if absent). Each frame it finds the single
// interactable the player is aiming at, shows only that one's prompt, and triggers it when the
// Interact action is pressed. Human and Player AI interact the same way: through the input layer.
public class PlayerInteractor : MonoBehaviour
{
    PlayerInputRouter input;
    Transform cameraTransform;

    // The interactable whose prompt is shown right now (what a human sees on screen), or null.
    public Interactable Focused { get; private set; }

    void Start()
    {
        input = GetComponent<PlayerInputRouter>() ?? PlayerInputRouter.Find();
        var cam = FindAnyObjectByType<PlayerCam>();
        cameraTransform = cam != null ? cam.transform : (Camera.main != null ? Camera.main.transform : null);
    }

    void Update()
    {
        Interactable best = null;
        if (cameraTransform != null)
            best = SelectBest(Interactable.All, transform.position, cameraTransform.position, cameraTransform.forward);

        if (best != Focused)
        {
            Focused = best;
        }

        var list = Interactable.All;
        for (int i = 0; i < list.Count; i++)
            list[i].SetFocused(list[i] == Focused);

        if (Focused != null && input != null && input.Current.InteractPressed)
        {
            RunLog.Event("interact")
                .Str("kind", Focused.InteractionKind)
                .Str("object", Focused.name)
                .Vec("pos", Focused.transform.position)
                .Send();
            Focused.Interact(this);
        }
    }

    // The usable interactable in reach with the smallest view angle, or null.
    public static Interactable SelectBest(IReadOnlyList<Interactable> candidates, Vector3 playerBody,
                                         Vector3 cameraPosition, Vector3 cameraForward)
    {
        Interactable best = null;
        float bestAngle = float.MaxValue;
        for (int i = 0; i < candidates.Count; i++)
        {
            var c = candidates[i];
            if (c == null || !c.CanInteract) continue;
            if (c.IsInReach(playerBody, cameraPosition, cameraForward, out float angle) && angle < bestAngle)
            {
                best = c;
                bestAngle = angle;
            }
        }
        return best;
    }
}
