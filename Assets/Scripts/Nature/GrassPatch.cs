using System.Collections.Generic;
using UnityEngine;

/* A grass clump animals graze; it shrinks as it's eaten and regrows by morning. */
public class GrassPatch : MonoBehaviour
{
    /* Every patch in the scene. */
    public static readonly List<GrassPatch> All = new List<GrassPatch>();

    [Header("Grazing")]
    [Tooltip("Bites an animal can take before the patch is grazed down to stubble")]
    public int bites = 3;

    [Tooltip("Size of the patch when fully grazed, as a share of its full size (height, width)")]
    public Vector2 grazedScale = new Vector2(0.2f, 0.75f);

    [Tooltip("How grown (0-1) the patch must be before animals will eat it again")]
    [Range(0f, 1f)]
    public float edibleAbove = 0.5f;

    [Header("Regrowth")]
    [Tooltip("In-game days to grow back from stubble during the day (it's also fully back every new morning)")]
    public float daysToRegrow = 1f;

    /* 0 = stubble, 1 = full grown. */
    public float Growth { get; private set; } = 1f;

    /* Animal currently walking to or eating this patch, so two don't pick it. */
    public FarmAnimal ClaimedBy { get; private set; }

    public bool IsEdible => Growth >= edibleAbove - 0.001f;

    private Vector3 fullScale;

    void Awake()
    {
        fullScale = transform.localScale;
    }

    void OnEnable()
    {
        All.Add(this);
    }

    void OnDisable()
    {
        All.Remove(this);
        ClaimedBy = null;
    }

    void Start()
    {
        if (GameClock.Instance != null)
            GameClock.Instance.OnNewDay += RegrowFully;
    }

    void OnDestroy()
    {
        if (GameClock.Instance != null)
            GameClock.Instance.OnNewDay -= RegrowFully;
    }

    void Update()
    {
        if (Growth >= 1f) return;
        if (GameClock.Instance != null && GameClock.Instance.IsPaused) return;
        /* Not while someone's actively eating it. */
        if (ClaimedBy != null) return;

        float secondsPerDay = GameClock.Instance != null ? GameClock.Instance.realSecondsPerDay : 120f;
        SetGrowth(Growth + Time.deltaTime / Mathf.Max(1f, secondsPerDay * daysToRegrow));
    }

    /* GRAZING */

    /* Reserves the patch for one animal; false if taken or eaten down. */
    public bool TryClaim(FarmAnimal animal)
    {
        if (ClaimedBy != null && ClaimedBy != animal) return false;
        if (!IsEdible) return false;
        ClaimedBy = animal;
        return true;
    }

    public void Release(FarmAnimal animal)
    {
        if (ClaimedBy == animal) ClaimedBy = null;
    }

    /* One mouthful. Returns false once there's nothing left to eat. */
    public bool TakeBite()
    {
        if (Growth <= 0.001f) return false;
        SetGrowth(Growth - 1f / Mathf.Max(1, bites));
        return Growth > 0.001f;
    }

    void RegrowFully()
    {
        SetGrowth(1f);
    }

    void SetGrowth(float g)
    {
        Growth = Mathf.Clamp01(g);
        float h = Mathf.Lerp(grazedScale.x, 1f, Growth);
        float w = Mathf.Lerp(grazedScale.y, 1f, Growth);
        transform.localScale = new Vector3(fullScale.x * w, fullScale.y * h, fullScale.z * w);
    }

    /* Nearest free, edible patch within range of the animal's home. */
    public static GrassPatch FindNearest(Vector3 from, Vector3 around, float maxDistance)
    {
        GrassPatch best = null;
        float bestDist = float.MaxValue;
        foreach (GrassPatch p in All)
        {
            if (p.ClaimedBy != null || !p.IsEdible) continue;
            if (VectorExt.FlatDistance(p.transform.position, around) > maxDistance) continue;

            /* A little randomness so a herd doesn't all trail to the same corner. */
            float d = VectorExt.FlatDistance(p.transform.position, from) * Random.Range(0.8f, 1.2f);
            if (d < bestDist)
            {
                bestDist = d;
                best = p;
            }
        }
        return best;
    }
}
