using UnityEditor;
using UnityEngine;

// Lostlight > Player Bot > Show Bot Senses (stage 6a): in Play mode, adds the player bot to the player in
// observe-only form (it senses and remembers, does not play), with its overlay, while you play yourself.
public static class PlayerBotMenu
{
    [MenuItem("Lostlight/Player Bot/Show Bot Senses (Play Mode)")]
    static void ShowSenses()
    {
        var body = Object.FindAnyObjectByType<PlayerMovement>();
        if (body == null) { Debug.LogWarning("[PlayerBot] No player in the scene."); return; }
        var bot = body.GetComponent<PlayerBot>();
        if (bot == null) bot = body.gameObject.AddComponent<PlayerBot>();
        bot.showOverlay = true;
        Selection.activeGameObject = body.gameObject;   // its gizmos show in the Scene view
        Debug.Log("[PlayerBot] Bot senses on: the overlay shows what the bot would see and hear.");
    }

    [MenuItem("Lostlight/Player Bot/Show Bot Senses (Play Mode)", true)]
    static bool CanShow() => EditorApplication.isPlaying;
}
