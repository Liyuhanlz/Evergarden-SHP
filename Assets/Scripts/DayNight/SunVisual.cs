using UnityEngine;

/* Draws a sun sphere along the light's direction and hides it at night. */
public class SunVisual : MonoBehaviour
{
    [Tooltip("The light whose direction the visual should track.")]
    public Transform sunLight;

    [Tooltip("Who the sun should appear far away from. Defaults to the main camera.")]
    public Transform viewer;

    [Tooltip("The DayNightCycle used to hide the visual at night.")]
    public DayNightCycle dayNightCycle;

    public float distance = 400f;

    private Renderer[] renderers;

    void Awake()
    {
        if (viewer == null && Camera.main != null)
            viewer = Camera.main.transform;

        renderers = GetComponentsInChildren<Renderer>(true);
    }

    void LateUpdate()
    {
        if (sunLight == null || viewer == null) return;

        /* Place the sun opposite the light's forward. */
        transform.position = viewer.position - sunLight.forward * distance;

        if (dayNightCycle != null)
            SetVisible(dayNightCycle.IsDaytime);
    }

    void SetVisible(bool visible)
    {
        for (int i = 0; i < renderers.Length; i++)
            renderers[i].enabled = visible;
    }
}
