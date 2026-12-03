using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;

/* Plays the interaction sound effects and adds a click to every UI button. */
public class GameSfx : MonoBehaviour
{
    public enum Kind
    {
        UIClick, MenuOpen, MenuClose,
        Till, Plant, Harvest, ToolGrab,
        Purchase, EggCollect,
        DoorCreak,
        BeatPerfect, BeatGood, BeatMiss
    }

    public static GameSfx Instance { get; private set; }

    [Header("UI")]
    public AudioClip uiClick;
    public AudioClip menuOpen;
    public AudioClip menuClose;

    [Header("Farming")]
    public AudioClip till;
    public AudioClip plant;
    [Tooltip("Looped while the watering can pours")]
    public AudioClip waterPourLoop;
    public AudioClip harvest;
    public AudioClip toolGrab;

    [Header("Shop & Animals")]
    [Tooltip("Cash register cha-ching when buying or selling")]
    public AudioClip purchase;
    public AudioClip eggCollect;

    [Header("Milking rhythm")]
    public AudioClip beatPerfect;
    public AudioClip beatGood;
    public AudioClip beatMiss;

    [Header("Doors")]
    public AudioClip doorCreak;

    [Header("Mix")]
    public AudioMixerGroup output;
    [Range(0f, 1f)] public float volume = 0.8f;
    [Range(0f, 1f)] public float uiVolume = 0.6f;

    [Tooltip("How often to look for newly made UI buttons to give the click sound")]
    public float buttonScanInterval = 1.5f;

    AudioSource flatSource;
    readonly HashSet<Selectable> hooked = new HashSet<Selectable>();
    readonly HashSet<XRGrabInteractable> hookedTools = new HashSet<XRGrabInteractable>();
    float nextScan;

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(this); return; }
        Instance = this;

        flatSource = gameObject.AddComponent<AudioSource>();
        flatSource.playOnAwake = false;
        flatSource.spatialBlend = 0f;
        flatSource.outputAudioMixerGroup = output;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Update()
    {
        /* unscaled -- the pause menu sets timeScale to 0 */
        if (Time.unscaledTime < nextScan) return;
        nextScan = Time.unscaledTime + buttonScanInterval;
        HookButtons();
    }

    void HookButtons()
    {
        foreach (Button b in FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (hooked.Add(b)) b.onClick.AddListener(() => Play(Kind.UIClick));
        foreach (Toggle t in FindObjectsByType<Toggle>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (hooked.Add(t)) t.onValueChanged.AddListener(_ => Play(Kind.UIClick));
        hooked.RemoveWhere(s => s == null);

        /* Knock when a tool is taken from the rack by hand. */
        foreach (ReturnToRackOnDrop tool in FindObjectsByType<ReturnToRackOnDrop>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            XRGrabInteractable grab = tool.GetComponent<XRGrabInteractable>();
            if (grab == null || !hookedTools.Add(grab)) continue;
            grab.selectEntered.AddListener(args =>
            {
                if (!(args.interactorObject is XRSocketInteractor))
                    Play(Kind.ToolGrab, args.interactableObject.transform.position, 0.05f);
            });
        }
    }

    public AudioClip ClipFor(Kind kind)
    {
        switch (kind)
        {
            case Kind.UIClick: return uiClick;
            case Kind.MenuOpen: return menuOpen;
            case Kind.MenuClose: return menuClose;
            case Kind.Till: return till;
            case Kind.Plant: return plant;
            case Kind.Harvest: return harvest;
            case Kind.ToolGrab: return toolGrab;
            case Kind.Purchase: return purchase;
            case Kind.EggCollect: return eggCollect;
            case Kind.DoorCreak: return doorCreak;
            case Kind.BeatPerfect: return beatPerfect;
            case Kind.BeatGood: return beatGood;
            case Kind.BeatMiss: return beatMiss;
        }
        return null;
    }

    /* Flat (not positioned) -- for UI and menus. */
    public static void Play(Kind kind)
    {
        if (Instance == null) return;
        AudioClip clip = Instance.ClipFor(kind);
        if (clip == null) return;
        bool ui = kind == Kind.UIClick || kind == Kind.MenuOpen || kind == Kind.MenuClose;
        Instance.flatSource.PlayOneShot(clip, ui ? Instance.uiVolume : Instance.volume);
    }

    /* Plays at a world position with a little pitch variation. */
    public static void Play(Kind kind, Vector3 position, float pitchJitter = 0.08f)
    {
        if (Instance == null) return;
        AudioClip clip = Instance.ClipFor(kind);
        if (clip == null) return;

        GameObject go = new GameObject("SFX " + kind);
        go.transform.position = position;
        AudioSource src = go.AddComponent<AudioSource>();
        src.clip = clip;
        src.volume = Instance.volume;
        src.pitch = 1f + Random.Range(-pitchJitter, pitchJitter);
        src.spatialBlend = 1f;
        src.minDistance = 1.5f;
        src.maxDistance = 25f;
        src.rolloffMode = AudioRolloffMode.Linear;
        src.outputAudioMixerGroup = Instance.output;
        src.Play();
        Destroy(go, clip.length / Mathf.Max(0.5f, src.pitch) + 0.1f);
    }

    /* Animal voice: 3D, fading to silence at Hearing Range. */
    public static void MakeAnimalVoice(AudioSource src, float hearingRange = 22f)
    {
        if (src == null) return;
        src.spatialBlend = 1f;
        src.rolloffMode = AudioRolloffMode.Linear;
        src.minDistance = 2f;
        src.maxDistance = hearingRange;
        src.dopplerLevel = 0f;
        src.playOnAwake = false;
    }

    /* Too far away to hear this source at all -- skip playing it. */
    public static bool OutOfEarshot(AudioSource src)
    {
        AudioListener listener = FindListener();
        if (src == null || listener == null) return false;
        return (listener.transform.position - src.transform.position).sqrMagnitude > src.maxDistance * src.maxDistance;
    }

    static AudioListener cachedListener;
    static AudioListener FindListener()
    {
        if (cachedListener == null || !cachedListener.isActiveAndEnabled)
            cachedListener = FindFirstObjectByType<AudioListener>();
        return cachedListener;
    }

    /* Sets up a looping source on an object, or null if no clip. */
    public static AudioSource MakeLoop(GameObject on, AudioClip clip)
    {
        if (clip == null) return null;
        AudioSource src = on.AddComponent<AudioSource>();
        src.clip = clip;
        src.loop = true;
        src.playOnAwake = false;
        src.spatialBlend = 1f;
        src.minDistance = 1f;
        src.maxDistance = 15f;
        src.rolloffMode = AudioRolloffMode.Linear;
        src.volume = Instance != null ? Instance.volume : 0.8f;
        if (Instance != null) src.outputAudioMixerGroup = Instance.output;
        return src;
    }
}
