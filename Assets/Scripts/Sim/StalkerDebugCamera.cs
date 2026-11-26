using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

// Debug view of the Stalker (Editor and development builds only): press ` (backquote) to switch between
// the player's view and a camera following the Stalker, and back. While it is on it shows the Stalker's
// mode, move, patrol zone and senses, its NavMesh path (line) and destination (marker), and a line to the
// player: green = sees, yellow = hears, red = neither. The player keeps their controls, so they can make
// noise or walk into view while watching. Presentation only: it changes nothing in the game.
// Not a character action, so it reads the key directly, like PlayerHealth's K debug key.
public class StalkerDebugCamera : MonoBehaviour
{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
    public Vector3 offset = new Vector3(0f, 6f, -9f);   // behind and above, in the Stalker's frame
    public float followSmoothing = 0.25f;

    StalkerMove stalker;
    NavMeshAgent agent;
    Transform player;
    Camera debugCam;
    Camera mainCam;
    LineRenderer pathLine;
    LineRenderer senseLine;
    GameObject destinationMarker;
    Vector3 velocity;
    bool on;
    GUIStyle style;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        Create();
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Create();

    static void Create()
    {
        if (FindAnyObjectByType<StalkerDebugCamera>() != null) return;
        if (FindAnyObjectByType<StalkerMove>() == null) return;
        new GameObject("_StalkerDebugCamera").AddComponent<StalkerDebugCamera>();
    }

    void Update()
    {
        var keyboard = UnityEngine.InputSystem.Keyboard.current;
        if (keyboard != null && keyboard.backquoteKey.wasPressedThisFrame) Toggle();
    }

    void Toggle()
    {
        if (stalker == null)
        {
            stalker = FindAnyObjectByType<StalkerMove>();
            if (stalker == null) return;
            agent = stalker.GetComponent<NavMeshAgent>();
            var pm = FindAnyObjectByType<PlayerMovement>();
            if (pm != null) player = pm.transform;
        }
        on = !on;
        if (on) TurnOn(); else TurnOff();
        RunLog.Event("debug.stalker_camera").Bool("on", on).Send();
    }

    void TurnOn()
    {
        mainCam = Camera.main;
        if (debugCam == null)
        {
            var go = new GameObject("StalkerCam");
            go.transform.SetParent(transform, false);
            debugCam = go.AddComponent<Camera>();
            if (mainCam != null) debugCam.CopyFrom(mainCam);
            debugCam.nearClipPlane = 0.1f;
            debugCam.GetUniversalAdditionalCameraData().renderPostProcessing = true;   // keep the game's look (fog, tunnel darkness)
            debugCam.farClipPlane = Mathf.Max(debugCam.farClipPlane, 1000f);
            pathLine = MakeLine("Path", new Color(0.3f, 0.8f, 1f), 0.25f);
            senseLine = MakeLine("ToPlayer", Color.red, 0.1f);
            destinationMarker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(destinationMarker.GetComponent<Collider>());
            destinationMarker.name = "Destination";
            destinationMarker.transform.SetParent(transform, false);
            destinationMarker.transform.localScale = Vector3.one * 1.2f;
            var r = destinationMarker.GetComponent<Renderer>();
            r.sharedMaterial = LineMaterial(new Color(0.3f, 0.8f, 1f));
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        debugCam.transform.position = TargetPosition();
        debugCam.transform.rotation = Quaternion.LookRotation(LookPoint() - debugCam.transform.position);
        debugCam.gameObject.SetActive(true);
        if (mainCam != null) mainCam.enabled = false;
        SetMarkersVisible(true);
    }

    void TurnOff()
    {
        if (debugCam != null) debugCam.gameObject.SetActive(false);
        if (mainCam != null) mainCam.enabled = true;
        SetMarkersVisible(false);
    }

    void SetMarkersVisible(bool visible)
    {
        if (pathLine != null) pathLine.enabled = visible;
        if (senseLine != null) senseLine.enabled = visible;
        if (destinationMarker != null) destinationMarker.SetActive(visible);
    }

    Vector3 TargetPosition()
    {
        Transform s = stalker.transform;
        Vector3 flatForward = s.forward; flatForward.y = 0f;
        if (flatForward.sqrMagnitude < 0.01f) flatForward = Vector3.forward;
        Quaternion yaw = Quaternion.LookRotation(flatForward.normalized);
        return s.position + yaw * offset;
    }

    Vector3 LookPoint() => stalker.transform.position + Vector3.up * 2.5f;

    void LateUpdate()
    {
        if (!on || stalker == null || debugCam == null) return;

        Transform cam = debugCam.transform;
        cam.position = Vector3.SmoothDamp(cam.position, TargetPosition(), ref velocity, followSmoothing);
        cam.rotation = Quaternion.Slerp(cam.rotation, Quaternion.LookRotation(LookPoint() - cam.position), 1f - Mathf.Exp(-8f * Time.deltaTime));

        if (agent != null && agent.isOnNavMesh && agent.hasPath)
        {
            var corners = agent.path.corners;
            pathLine.positionCount = corners.Length;
            for (int i = 0; i < corners.Length; i++) pathLine.SetPosition(i, corners[i] + Vector3.up * 0.3f);
            destinationMarker.SetActive(true);
            destinationMarker.transform.position = agent.destination + Vector3.up * 0.6f;
        }
        else
        {
            pathLine.positionCount = 0;
            destinationMarker.SetActive(false);
        }

        if (player != null)
        {
            var p = stalker.LastPercept;
            Color c = p.CanSee ? Color.green : p.CanHear ? Color.yellow : Color.red;
            senseLine.startColor = senseLine.endColor = c;
            SetColor(senseLine.sharedMaterial, c);
            senseLine.positionCount = 2;
            senseLine.SetPosition(0, stalker.transform.position + Vector3.up * stalker.EyeHeightWorld);
            senseLine.SetPosition(1, player.position);
        }
    }

    void OnGUI()
    {
        if (!on || stalker == null) return;
        if (style == null)
        {
            style = new GUIStyle(GUI.skin.label) { fontSize = 18 };
            style.normal.textColor = Color.white;
        }
        var p = stalker.LastPercept;
        float dist = player != null ? Vector3.Distance(stalker.transform.position, player.position) : -1f;
        string zone = stalker.PatrolZoneId;
        string here = ZoneRegistry.IdAt(stalker.transform.position);
        string text =
            "STALKER CAMERA  (press ` to go back)\n" +
            $"mode: {StalkerActionCatalogue.LogName(stalker.Mode)}   move: {StalkerActionCatalogue.LogName(stalker.CurrentAction)}   ({stalker.ModeName})\n" +
            $"in zone: {here}   patrol target zone: {(string.IsNullOrEmpty(zone) ? "-" : zone)}\n" +
            $"sees you: {(p.CanSee ? "YES" : "no")}   hears you: {(p.CanHear ? "YES" : "no")}   distance: {dist:0} m\n" +
            $"speed: {(agent != null ? agent.velocity.magnitude : 0f):0.0} m/s   stunned: {(stalker.IsStunned ? "yes" : "no")}";
        var rect = new Rect(20, 20, 900, 140);
        var shadow = new Rect(rect.x + 2, rect.y + 2, rect.width, rect.height);
        var old = style.normal.textColor;
        style.normal.textColor = Color.black; GUI.Label(shadow, text, style);
        style.normal.textColor = old; GUI.Label(rect, text, style);
    }

    LineRenderer MakeLine(string name, Color color, float width)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var line = go.AddComponent<LineRenderer>();
        line.widthMultiplier = width;
        line.positionCount = 0;
        line.useWorldSpace = true;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.sharedMaterial = LineMaterial(color);
        line.startColor = line.endColor = color;
        return line;
    }

    static Material LineMaterial(Color color)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        var m = new Material(shader);
        SetColor(m, color);
        return m;
    }

    static void SetColor(Material m, Color color)
    {
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
        if (m.HasProperty("_Color")) m.SetColor("_Color", color);
    }

    void OnDestroy()
    {
        if (on && mainCam != null) mainCam.enabled = true;
    }
#endif
}
