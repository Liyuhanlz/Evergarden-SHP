using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.UI;

/* Attach to your Settings panel GameObject. */

public class SettingsMenu : MonoBehaviour
{
    [Header("Audio")]
    [Tooltip("The Audio Mixer that controls master volume")]
    public AudioMixer audioMixer;

    [Tooltip("The exposed parameter name on the Audio Mixer")]
    public string mixerParameterName = "MasterVolume";

    [Header("UI")]
    public Slider volumeSlider;

    [Header("Turning")]
    public Image smoothTurnButton;
    public Image snapTurnButton;
    public Color selectedColor = new Color(1f, 0.85f, 0.3f, 1f);
    public Color unselectedColor = Color.white;

    [Header("Panels")]
    [Tooltip("The pause panel to return to when Save is pressed")]
    public GameObject pausePanel;

    /* Slider value when settings opened, to revert if not saved. */
    private float volumeOnOpen;

    /* UNITY LIFECYCLE */
    void Start()
    {
        float savedVolume = TutorialProgress.SavedVolume;
        volumeSlider.value = savedVolume;
        ApplyVolume(savedVolume);
    }

    void OnEnable()
    {
        /* Snapshot current value when panel opens */
        volumeOnOpen = TutorialProgress.SavedVolume;
        volumeSlider.value = volumeOnOpen;
        ApplyVolume(volumeOnOpen);
        RefreshTurnButtons();
    }

    /* CALLED BY SMOOTH / SNAP TURN BUTTONS */
    public void ChooseSmoothTurn() => SetTurn(false);
    public void ChooseSnapTurn() => SetTurn(true);

    void SetTurn(bool snap)
    {
        TutorialProgress.ChooseTurnStyle(snap);
        RefreshTurnButtons();
    }

    void RefreshTurnButtons() => TutorialProgress.PaintTurnButtons(smoothTurnButton, snapTurnButton, selectedColor, unselectedColor);

    /* CALLED BY SLIDER onValueChanged IN INSPECTOR */
    public void OnVolumeChanged(float value)
    {
        /* Preview the volume change live without saving yet */
        ApplyVolume(value);
    }

    /* CALLED BY SAVE BUTTON onClick IN INSPECTOR */
    public void OnSavePressed()
    {
        /* Commit the current slider value to PlayerPrefs */
        TutorialProgress.SaveVolume(volumeSlider.value);

        ReturnToPause();
    }

    /* CALLED BY BACK/CANCEL BUTTON onClick (optional) */
    public void OnCancelPressed()
    {
        /* Revert to the value from before settings was opened */
        ApplyVolume(volumeOnOpen);
        volumeSlider.value = volumeOnOpen;

        ReturnToPause();
    }

    /* Replay Tutorial button: clears tutorial progress and loads the tutorial. */
    public void OnReplayTutorialPressed()
    {
        TutorialProgress.Replay();
    }

    /* HELPERS */
    void ReturnToPause()
    {
        gameObject.SetActive(false);

        if (pausePanel != null)
            pausePanel.SetActive(true);
    }

    /* Silent without a mixer here, as before (StartMenu falls back to the listener) */
    void ApplyVolume(float value)
    {
        if (audioMixer != null) TutorialProgress.ApplyVolume(audioMixer, mixerParameterName, value);
    }
}