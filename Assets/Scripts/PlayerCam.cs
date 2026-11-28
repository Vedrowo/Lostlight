using UnityEngine;

public class PlayerCam : MonoBehaviour
{
    public Transform orientation;

    float xRotation;
    float yRotation;

    void Awake()
    {
        GameSettings.EnsureExists();
    }

    PlayerInputRouter input;

    void Start()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        input = PlayerInputRouter.Find();

        // Start facing the way the player is rotated in the scene (the orientation follows the player's Y rotation).
        yRotation = orientation != null ? orientation.eulerAngles.y : transform.eulerAngles.y;
    }

    void Update()
    {
        // Degrees to turn this frame (mouse sensitivity is applied by the human input source).
        Vector2 look = input != null ? input.Current.Look : Vector2.zero;
        float mouseX = look.x;
        float mouseY = look.y;

        yRotation += mouseX;
        xRotation -= mouseY;
        xRotation = Mathf.Clamp(xRotation, -90f, 90f);

        transform.rotation = Quaternion.Euler(xRotation, yRotation, 0);
        orientation.rotation = Quaternion.Euler(0, yRotation, 0);
    }

    public void SetRotation(Quaternion rot)
    {
        Vector3 e = rot.eulerAngles;

        float pitch = e.x;
        if (pitch > 180f) pitch -= 360f;

        xRotation = Mathf.Clamp(pitch, -90f, 90f);
        yRotation = e.y;
        transform.rotation = Quaternion.Euler(xRotation, yRotation, 0f);

        if (orientation != null)
            orientation.rotation = Quaternion.Euler(0f, yRotation, 0f);
    }
}
