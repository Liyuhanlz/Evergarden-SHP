using UnityEngine;
using UnityEngine.UI;

/* Smooth/snap turning setting, swapped in for the pause panel. */
public class TurnSettingsPanel : MonoBehaviour
{
    public GameObject pausePanel;
    public Image smoothTurnButton;
    public Image snapTurnButton;
    public Color selectedColor = new Color(1f, 0.85f, 0.3f, 1f);
    public Color unselectedColor = Color.white;

    void Awake()
    {
        if (pausePanel == null && MenuManager.Instance != null) pausePanel = MenuManager.Instance.pausePanel;
    }

    void OnEnable() => Refresh();

    void Update()
    {
        /* Pause closed (Menu pressed again) while this was up -- go with it */
        if (Time.timeScale > 0.5f) gameObject.SetActive(false);
    }

    public void Open()
    {
        if (pausePanel != null)
        {
            transform.SetPositionAndRotation(pausePanel.transform.position, pausePanel.transform.rotation);
            pausePanel.SetActive(false);
        }
        gameObject.SetActive(true);
    }

    public void Back()
    {
        gameObject.SetActive(false);
        if (pausePanel != null) pausePanel.SetActive(true);
    }

    public void ChooseSmoothTurn() => SetTurn(false);
    public void ChooseSnapTurn() => SetTurn(true);

    void SetTurn(bool snap)
    {
        TutorialProgress.ChooseTurnStyle(snap);
        Refresh();
    }

    void Refresh() => TutorialProgress.PaintTurnButtons(smoothTurnButton, snapTurnButton, selectedColor, unselectedColor);
}
