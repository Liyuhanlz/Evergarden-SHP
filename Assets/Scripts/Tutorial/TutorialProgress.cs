using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;

/* Tutorial progress saved in PlayerPrefs: done flag, turn style and shown hints. */
public static class TutorialProgress
{
    public const string TutorialScene = "Tutorial";
    public const string FarmScene = "Prototype";
    /* The start menu lives in the farmhouse's home room inside the farm scene */
    public const string MenuScene = FarmScene;

    /* Open the farm in the home room at the start menu. */
    public static bool ShowStartMenu { get; set; } = true;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        ShowStartMenu = true;
        Requested = false;
    }

    const string DoneKey = "Tutorial_Done";
    /* 0 = smooth, 1 = snap */
    const string TurnKey = "Comfort_TurnStyle";
    const string HintPrefix = "Hint_Seen_";
    const string HintListKey = "Hint_Seen_List";

    public static bool IsDone => PlayerPrefs.GetInt(DoneKey, 0) == 1;

    /* Set when the player chose to enter the tutorial. */
    public static bool Requested { get; set; }

    public static void MarkDone()
    {
        PlayerPrefs.SetInt(DoneKey, 1);
        PlayerPrefs.Save();
    }

    /* Turn style */
    public static bool HasTurnStyle => PlayerPrefs.HasKey(TurnKey);
    public static bool UseSnapTurn => PlayerPrefs.GetInt(TurnKey, 0) == 1;

    public static void SetTurnStyle(bool snap)
    {
        PlayerPrefs.SetInt(TurnKey, snap ? 1 : 0);
        PlayerPrefs.Save();
    }

    /* Turns on one of the two turn providers. */
    public static void ApplyTurnStyle(GameObject rig, bool snap)
    {
        if (rig == null || LocomotionLock.IsLocked) return;

        var smooth = rig.GetComponentInChildren<ActionBasedContinuousTurnProvider>(true);
        var snapTurn = rig.GetComponentInChildren<ActionBasedSnapTurnProvider>(true);
        if (smooth == null || snapTurn == null) return;

        smooth.enabled = !snap;
        snapTurn.enabled = snap;
    }

    /* The saved choice, or (none saved yet) whichever provider the rig has on. */
    public static bool CurrentSnap
    {
        get
        {
            if (HasTurnStyle) return UseSnapTurn;
            var snapTurn = Object.FindFirstObjectByType<ActionBasedSnapTurnProvider>();
            return snapTurn != null && snapTurn.enabled;
        }
    }

    /* Saves the choice and applies it straight away (rig found if not given). */
    public static void ChooseTurnStyle(bool snap, GameObject rig = null)
    {
        SetTurnStyle(snap);
        if (rig == null)
        {
            XROrigin origin = Object.FindFirstObjectByType<XROrigin>();
            if (origin != null) rig = origin.gameObject;
        }
        ApplyTurnStyle(rig, snap);
    }

    /* Highlights whichever of a panel's Smooth / Snap buttons is current. */
    public static void PaintTurnButtons(Image smoothButton, Image snapButton, Color selected, Color unselected)
    {
        bool snap = CurrentSnap;
        if (smoothButton != null) smoothButton.color = snap ? unselected : selected;
        if (snapButton != null) snapButton.color = snap ? selected : unselected;
    }

    /* Volume */
    public const string VolumeKey = "MasterVolume";
    public static float SavedVolume => PlayerPrefs.GetFloat(VolumeKey, 1f);

    public static void SaveVolume(float value)
    {
        PlayerPrefs.SetFloat(VolumeKey, value);
        PlayerPrefs.Save();
    }

    /* 0..1 slider value -> mixer decibels (or the listener volume without a mixer) */
    public static void ApplyVolume(AudioMixer mixer, string parameter, float value)
    {
        if (mixer != null) mixer.SetFloat(parameter, Mathf.Log10(Mathf.Clamp(value, 0.0001f, 1f)) * 20f);
        else AudioListener.volume = value;
    }

    /* One-time hints */
    public static bool HintSeen(string id) => PlayerPrefs.GetInt(HintPrefix + id, 0) == 1;

    public static void MarkHintSeen(string id)
    {
        if (string.IsNullOrEmpty(id) || HintSeen(id)) return;
        PlayerPrefs.SetInt(HintPrefix + id, 1);

        /* PlayerPrefs can't enumerate keys, so keep our own list to clear later */
        string list = PlayerPrefs.GetString(HintListKey, "");
        PlayerPrefs.SetString(HintListKey, list.Length == 0 ? id : list + "|" + id);
        PlayerPrefs.Save();
    }

    /* Replay */
    public static void ResetProgress()
    {
        PlayerPrefs.DeleteKey(DoneKey);

        string list = PlayerPrefs.GetString(HintListKey, "");
        foreach (string id in list.Split('|'))
            if (id.Length > 0) PlayerPrefs.DeleteKey(HintPrefix + id);
        PlayerPrefs.DeleteKey(HintListKey);

        PlayerPrefs.Save();
    }

    public static void Replay()
    {
        ResetProgress();
        Requested = true;
        Time.timeScale = 1f;
        SceneManager.LoadScene(TutorialScene);
    }
}
