using System.Collections;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.SceneManagement;

/* A door used by looking at it and pressing A: fades out, moves the player
   to Destination (or loads a scene), then fades back in. */
[RequireComponent(typeof(GazeInteractable))]
public class HouseDoor : MonoBehaviour
{
    [Tooltip("Where the player ends up, facing this transform's blue Z axis")]
    public Transform destination;

    [Tooltip("Used instead of Destination when set: loads this scene")]
    public string loadScene = "";

    [Tooltip("Shown on the faded screen while moving")]
    public string fadeMessage = "";

    public AudioSource doorSound;

    [Tooltip("Destination is inside the home room: the cat comes in with the player")]
    public bool intoRoom = true;

    [Tooltip("The cat follows the player through (off for the barn -- it stays out on the farm)")]
    public bool bringCat = true;

    bool busy;

    void Awake()
    {
        GetComponent<GazeInteractable>().onInteractPressed.AddListener(Use);
    }

    public void Use()
    {
        if (busy) return;
        if (destination == null && string.IsNullOrEmpty(loadScene)) return;
        StartCoroutine(Travel());
    }

    IEnumerator Travel()
    {
        busy = true;
        if (MenuManager.Instance != null) MenuManager.Instance.CloseAllMenus();
        if (doorSound != null) doorSound.Play();
        else GameSfx.Play(GameSfx.Kind.DoorCreak, transform.position);

        yield return ScreenFader.Out(fadeMessage);

        if (!string.IsNullOrEmpty(loadScene))
        {
            Time.timeScale = 1f;
            SceneManager.LoadScene(loadScene);
            yield break;
        }

        MovePlayer(destination);
        if (bringCat) BringCat(destination, intoRoom);
        yield return null;

        yield return ScreenFader.In();
        busy = false;
    }

    /* Bring the cat along with the player. */
    public static void BringCat(Transform to, bool indoors)
    {
        Cat cat = FindFirstObjectByType<Cat>();
        if (cat == null || to == null) return;

        Vector3 flatFwd = to.forward; flatFwd.y = 0f;
        if (flatFwd.sqrMagnitude < 0.001f) flatFwd = Vector3.forward;
        flatFwd.Normalize();
        Vector3 side = Vector3.Cross(Vector3.up, flatFwd);
        Vector3 spot = to.position + flatFwd * 0.9f + side * 0.6f;

        cat.Relocate(spot, indoors ? spot : cat.OriginalHome);
    }

    public static void MovePlayer(Transform to)
    {
        XROrigin origin = FindFirstObjectByType<XROrigin>();
        if (origin == null || to == null) return;

        var cc = origin.GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;

        Vector3 forward = to.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.001f) forward = Vector3.forward;

        origin.MatchOriginUpCameraForward(Vector3.up, forward.normalized);
        origin.MoveCameraToWorldLocation(to.position + Vector3.up * origin.CameraInOriginSpaceHeight);

        /* Keep the rig's body over the floor. */
        Transform rig = origin.transform;
        Vector3 feet = new Vector3(rig.position.x, to.position.y, rig.position.z);
        if (!Physics.Raycast(feet + Vector3.up * 1.5f, Vector3.down, 3f, ~0, QueryTriggerInteraction.Ignore))
            rig.position = to.position;
        else
            rig.position = new Vector3(rig.position.x, to.position.y, rig.position.z);

        if (cc != null) cc.enabled = true;
    }
}
