using UnityEngine;

// A ritual candle (stage 4f, D32). The owner places five on the map; RitualSite keeps three per run.
// Using it picks it up; RitualSite later moves this same object onto a slot of the circle and lights it.
public class RitualCandle : Interactable
{
    [Tooltip("Unique id, used to choose the run's candles reproducibly and in the run log.")]
    public string candleId;

    RitualSite site;
    bool collected;
    bool placed;
    CandleFlame flame;

    public string Id => string.IsNullOrEmpty(candleId) ? name : candleId;
    public bool IsPlaced => placed;

    public override string InteractionKind => "candle";

    public override bool CanInteract => site != null && !collected && RitualSite.PlayerCanAct();

    public void Bind(RitualSite owner) => site = owner;

    public override void Interact(PlayerInteractor interactor)
    {
        if (!CanInteract) return;
        collected = true;
        site.PickUp(this, interactor != null ? interactor.transform.position : transform.position);
    }

    // Stands the candle on a slot: the bottom of its mesh on the slot point, centred over it.
    public void PlaceOn(Transform slot)
    {
        placed = true;
        transform.SetParent(slot, true);
        transform.rotation = slot.rotation;
        transform.position = slot.position;
        gameObject.SetActive(true);

        if (TryGetBounds(out Bounds b))
        {
            Vector3 offset = slot.position - new Vector3(b.center.x, b.min.y, b.center.z);
            transform.position += offset;
        }
    }

    public void Ignite(Material flameMaterial)
    {
        if (flame == null)
        {
            flame = GetComponent<CandleFlame>();
            if (flame == null) flame = gameObject.AddComponent<CandleFlame>();
        }
        flame.Ignite(flameMaterial);
    }

    // Episode reset (stage 5b): not picked up, not placed, not lit. RitualSite puts it back where it was.
    public void ResetCandle()
    {
        collected = false;
        placed = false;
        var lit = GetComponent<CandleFlame>();
        if (lit != null)
        {
            lit.Extinguish();
            Destroy(lit);
        }
        flame = null;
    }

    public bool TryGetBounds(out Bounds bounds)
    {
        bounds = default;
        bool found = false;
        foreach (var r in GetComponentsInChildren<Renderer>())
        {
            if (r is ParticleSystemRenderer) continue;
            if (!found) { bounds = r.bounds; found = true; }
            else bounds.Encapsulate(r.bounds);
        }
        return found;
    }
}
