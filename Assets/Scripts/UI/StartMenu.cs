using System.Collections;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/* Start menu in the home room: Tutorial, Start Game, Settings and Quit. */
public class StartMenu : MonoBehaviour
{
    public string tutorialSceneName = TutorialProgress.TutorialScene;

    [Header("Panels")]
    [Tooltip("The whole floating menu canvas")]
    public GameObject menuCanvas;
    public GameObject mainPanel;
    public GameObject settingsPanel;
    [Tooltip("Shown on the Tutorial button until the tutorial has been finished once")]
    public GameObject recommendedTag;

    [Header("Home room")]
    [Tooltip("Where the player wakes up, facing the menu")]
    public Transform menuSpawn;
    [Tooltip("The room's front door -- locked until Start Game")]
    public RoomDoorExit door;
    [Tooltip("Editor only: start in the room with the menu when pressing Play in this scene")]
    public bool showWhenPlayingInEditor = true;

    [Header("Settings")]
    public Slider volumeSlider;
    public AudioMixer audioMixer;
    public string mixerParameterName = "MasterVolume";
    public Image smoothTurnButton;
    public Image snapTurnButton;
    public Color selectedColor = new Color(1f, 0.85f, 0.3f, 1f);
    public Color unselectedColor = new Color(1f, 1f, 1f, 1f);
    [Tooltip("The XR Origin, so a new turn style takes effect straight away")]
    public GameObject xrOrigin;

    [Header("Fade")]
    public string loadingMessage = "Loading...";

    /// <summary>True while the start menu is up (one-time farm hints wait for it to go).</summary>
    public static bool InMenu { get; private set; }

    bool loading;

    void Start()
    {
        if (recommendedTag != null) recommendedTag.SetActive(!TutorialProgress.IsDone);

        float vol = TutorialProgress.SavedVolume;
        if (volumeSlider != null)
        {
            volumeSlider.SetValueWithoutNotify(vol);
            volumeSlider.onValueChanged.AddListener(OnVolumeChanged);
        }
        ApplyVolume(vol);
        RefreshTurnButtons();

        if (door != null) door.onExited.AddListener(OnLeftHome);

        bool show = TutorialProgress.ShowStartMenu && (!Application.isEditor || showWhenPlayingInEditor);
        if (show) StartCoroutine(WakeUpInRoom());
        else HideMenu();
    }

    void OnDestroy()
    {
        InMenu = false;
    }

    IEnumerator WakeUpInRoom()
    {
        InMenu = true;
        if (door != null) door.locked = true;
        if (menuCanvas != null) menuCanvas.SetActive(true);
        ShowMain();

        /* Black until the player is lined up with the menu. */
        ScreenFader.SnapOut();

        HouseDoor.MovePlayer(menuSpawn);
        /* let the cat's own Start run first */
        yield return null;
        HouseDoor.BringCat(menuSpawn, true);

        /* Line up again once head tracking is live. */
        yield return new WaitForSecondsRealtime(0.4f);
        if (InMenu) HouseDoor.MovePlayer(menuSpawn);
        yield return new WaitForSecondsRealtime(0.6f);
        if (InMenu) HouseDoor.MovePlayer(menuSpawn);

        yield return ScreenFader.In();
    }

    void Update()
    {
        /* The farm day doesn't tick while the player is still at the menu */
        if (InMenu && GameClock.Instance != null && !GameClock.Instance.IsPaused)
            GameClock.Instance.IsPaused = true;
    }

    void HideMenu()
    {
        if (menuCanvas != null) menuCanvas.SetActive(false);
    }

    /* Main buttons */
    public void StartTutorial()
    {
        TutorialProgress.Requested = true;
        Load(tutorialSceneName);
    }

    /* Hide the menu and unlock the door. */
    public void StartGame()
    {
        HideMenu();
        if (door != null) door.locked = false;
        if (ControllerHint.Instance != null)
            ControllerHint.Instance.Show(HintHand.Right, HintButton.Grip, "Walk to the door, hold Grip on it and pull it open");
    }

    void OnLeftHome()
    {
        if (!InMenu) return;
        InMenu = false;
        TutorialProgress.ShowStartMenu = false;
        if (ControllerHint.Instance != null) ControllerHint.Instance.Hide();
        if (GameClock.Instance != null) GameClock.Instance.IsPaused = false;
    }

    public void OpenSettings()
    {
        if (mainPanel != null) mainPanel.SetActive(false);
        if (settingsPanel != null) settingsPanel.SetActive(true);
    }

    public void ShowMain()
    {
        if (settingsPanel != null) settingsPanel.SetActive(false);
        if (mainPanel != null) mainPanel.SetActive(true);
    }

    public void ExitGame()
    {
        Debug.Log("Exit Game pressed");
        Application.Quit();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#endif
    }

    void Load(string scene)
    {
        if (loading) return;
        loading = true;
        Time.timeScale = 1f;
        StartCoroutine(LoadRoutine(scene));
    }

    IEnumerator LoadRoutine(string scene)
    {
        yield return ScreenFader.Out(loadingMessage);
        SceneManager.LoadScene(scene);
    }

    /* Settings */
    public void OnVolumeChanged(float value)
    {
        ApplyVolume(value);
        TutorialProgress.SaveVolume(value);
    }

    void ApplyVolume(float value) => TutorialProgress.ApplyVolume(audioMixer, mixerParameterName, value);

    public void ChooseSmoothTurn() => SetTurn(false);
    public void ChooseSnapTurn() => SetTurn(true);

    void SetTurn(bool snap)
    {
        TutorialProgress.ChooseTurnStyle(snap, xrOrigin);
        RefreshTurnButtons();
    }

    void RefreshTurnButtons() => TutorialProgress.PaintTurnButtons(smoothTurnButton, snapTurnButton, selectedColor, unselectedColor);
}
