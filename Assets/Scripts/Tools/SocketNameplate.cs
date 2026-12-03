using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using TMPro;

/* Shows the name of whatever tool is in this rack socket. */
[RequireComponent(typeof(XRSocketInteractor))]
public class SocketNameplate : MonoBehaviour
{
    public TextMeshProUGUI nameplateText;

    [Tooltip("Shown while nothing is seated in this socket")]
    public string emptyText = "";

    private XRSocketInteractor socket;

    void Awake()
    {
        socket = GetComponent<XRSocketInteractor>();
    }

    void OnEnable()
    {
        socket.selectEntered.AddListener(OnToolSeated);
        socket.selectExited.AddListener(OnToolRemoved);

        /* Read what's already seated. */
        RefreshFromCurrentlySeated();
    }

    void OnDisable()
    {
        socket.selectEntered.RemoveListener(OnToolSeated);
        socket.selectExited.RemoveListener(OnToolRemoved);
    }

    void OnToolSeated(SelectEnterEventArgs args)
    {
        SetText(NameFor(args.interactableObject.transform));
    }

    void OnToolRemoved(SelectExitEventArgs args)
    {
        SetText(emptyText);
    }

    void RefreshFromCurrentlySeated()
    {
        if (socket.interactablesSelected.Count > 0)
        {
            Transform seated = (socket.interactablesSelected[0] as Component)?.transform;
            SetText(seated != null ? NameFor(seated) : emptyText);
        }
        else
        {
            SetText(emptyText);
        }
    }

    string NameFor(Transform tool)
    {
        Informational info = tool.GetComponent<Informational>();
        if (info != null && info.infoData != null)
            return info.infoData.displayName;

        /* Fall back to the GameObject's name. */
        return tool.name;
    }

    void SetText(string text)
    {
        if (nameplateText != null) nameplateText.text = text;
    }
}
