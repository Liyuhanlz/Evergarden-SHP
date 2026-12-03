using UnityEngine;

/* Blends the skybox between day and night to follow the sun angle. */
public class SkyboxDayNightBlend : MonoBehaviour
{
    [Tooltip("The DayNightCycle driving the sun. Auto-found in the scene if left empty.")]
    public DayNightCycle dayNightCycle;

    [Tooltip("Material using the Skybox/Cubemap Blend shader. Defaults to RenderSettings.skybox " +
             "-- assign the skybox material in Window > Rendering > Lighting > Environment first.")]
    public Material skyboxMaterial;

    [Header("Day/Night Look (matches the packaged Day/Night demo materials)")]
    public float dayExposure = 1.98f;
    public float nightExposure = 2.26f;
    public Color dayTint = new Color(0.29223037f, 0.30331424f, 0.31132078f);
    public Color nightTint = new Color(0.14150941f, 0.14150941f, 0.14150941f);

    private const string BlendProperty = "_CubemapTransition";
    private const string ExposureProperty = "_Exposure";
    private const string TintProperty = "_TintColor";

    void Awake()
    {
        if (dayNightCycle == null)
            dayNightCycle = FindObjectOfType<DayNightCycle>();

        if (skyboxMaterial == null)
            skyboxMaterial = RenderSettings.skybox;
    }

    void Update()
    {
        if (dayNightCycle == null || skyboxMaterial == null) return;

        /* 0 = day, 1 = night; stays at night from dusk to dawn. */
        float dayAmount = Mathf.Clamp01(Mathf.Sin(dayNightCycle.CurrentSunAngle * Mathf.Deg2Rad));

        skyboxMaterial.SetFloat(BlendProperty, 1f - dayAmount);
        skyboxMaterial.SetFloat(ExposureProperty, Mathf.Lerp(nightExposure, dayExposure, dayAmount));
        skyboxMaterial.SetColor(TintProperty, Color.Lerp(nightTint, dayTint, dayAmount));
    }
}
