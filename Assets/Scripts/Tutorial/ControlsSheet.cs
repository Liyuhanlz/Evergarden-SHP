using UnityEngine;

/* Controls cheat sheet, swapped in for the pause panel. */
public class ControlsSheet : MonoBehaviour
{
    public GameObject pausePanel;

    void Awake()
    {
        if (pausePanel == null && MenuManager.Instance != null) pausePanel = MenuManager.Instance.pausePanel;
    }

    void Update()
    {
        /* Close the sheet when pause closes. */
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

    /* Controls -> Replay Tutorial */
    public void ReplayTutorial() => TutorialProgress.Replay();

    public void Back()
    {
        gameObject.SetActive(false);
        if (pausePanel != null) pausePanel.SetActive(true);
    }
}
