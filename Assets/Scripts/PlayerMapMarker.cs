using UnityEngine;

// Switched off on 2026-11-29 (owner): the map image is still the old map, and Update logged every frame,
// which would slow the training runs. The script stays so the scenes keep their component and references;
// the owner reworks the map after the ML stages. Tick `markerActive` to use it again.
public class PlayerMapMarker : MonoBehaviour
{
    [Tooltip("Off until the map is updated to MainGame 1 (2026-11-29).")]
    public bool markerActive = false;

    [Header("References")]
    public Transform player;
    public RectTransform mapImage;
    public RectTransform rect;

    [Header("Terrain (MANUAL)")]
    public Terrain targetTerrain;

    private Vector3 terrainPos;
    private Vector3 terrainSize;

    void Start()
    {
        if (!markerActive) { enabled = false; return; }
        if (targetTerrain == null)
        {
            Debug.LogError("No terrain assigned to PlayerMapMarker!");
            return;
        }

        terrainPos = targetTerrain.transform.position;
        terrainSize = targetTerrain.terrainData.size;
    }

    void Update()
    {
        if (targetTerrain == null || player == null) return;

        Vector3 p = player.position;

        float normalizedX = (p.x - terrainPos.x) / terrainSize.x;
        float normalizedY = (p.z - terrainPos.z) / terrainSize.z;

        normalizedX = Mathf.Clamp01(normalizedX);
        normalizedY = Mathf.Clamp01(normalizedY);

        Vector2 size = mapImage.rect.size;

        rect.anchoredPosition = new Vector2(
            (normalizedX - 0.5f) * size.x,
            (normalizedY - 0.5f) * size.y
        );
    }
}
