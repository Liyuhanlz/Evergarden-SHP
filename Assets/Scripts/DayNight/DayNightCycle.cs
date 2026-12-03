using UnityEngine;

public class DayNightCycle : MonoBehaviour
{
    public Light sunLight;

    /* 6:00 AM is 0 degrees (horizon) and noon is 90 degrees (overhead). */
    public float startAngle = 0f;
    public float endAngle = 360f;

    [Header("Settings")]
    public float maxIntensity = 1f;

    /* Current sun angle, shared with the skybox blend. */
    public float CurrentSunAngle { get; private set; }
    public bool IsDaytime { get; private set; }

    private void Awake()
    {
        if (sunLight == null)
        {
            sunLight = GetComponent<Light>();
        }
    }

    void Update()
    {
        if (GameClock.Instance == null || sunLight == null) return;

        float time = GameClock.Instance.TimeOfDay;

        /* Rotate the sun. */
        float angle = Mathf.Lerp(startAngle, endAngle, time);
        sunLight.transform.rotation = Quaternion.Euler(angle, -30f, 0f);
        CurrentSunAngle = angle;

        /* Set light intensity from the sun angle, not eulerAngles (it clamps to +/-90). */
        IsDaytime = angle > 0f && angle < 180f;
        sunLight.intensity = IsDaytime ? maxIntensity : 0f;
    }
}