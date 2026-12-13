using UnityEngine;

public class GameSettings : MonoBehaviour
{
    public static GameSettings Instance { get; private set; }

    public float masterVolume = 10f;
    public float mouseSensitivityX = 130f;   // lowered from 200 (2026-12-10, owner request); the Menu scene's _gameSettings object holds the same value
    public float mouseSensitivityY = 100f;   // lowered from 150 (2026-12-10, owner request)

    void Awake()
    {
        if (Instance != null) { Destroy(gameObject); return; }
        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    // Add this static method
    public static void EnsureExists()
    {
        if (Instance == null)
        {
            new GameObject("_GameSettings").AddComponent<GameSettings>();
        }
    }
}