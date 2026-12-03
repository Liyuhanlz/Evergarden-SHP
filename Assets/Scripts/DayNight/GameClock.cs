using System;
using UnityEngine;
using UnityEngine.Events;

public class GameClock : MonoBehaviour
{
    public static GameClock Instance
    {
        get;
        private set;
    }

    [Tooltip("Real seconds for one whole in-game day (24 hours). 600 = a 10-minute day, 25 real seconds " +
             "per in-game hour -- a little quicker than Stardew Valley (~14 min for its 6am-2am day) " +
             "and Minecraft (20 min). Turn it down only for testing.")]
    public float realSecondsPerDay = 600f;
    public int dayStartHour = 6;

    public int CurrentDay { get; private set; } = 1;
    public int CurrentHour { get; private set; } = 6;
    public int CurrentMinute { get; private set; } = 0;

    public float TimeOfDay { get; private set; } = 0f;

    /* In-game hours since day 1, continuous across midnight and skipped nights. */
    public float TotalHours => (CurrentDay - 1) * 24f + dayStartHour + TimeOfDay * 24f;

    /* Pauses day progression without changing Time.timeScale. */
    private bool isPaused;
    public bool IsPaused
    {
        get => isPaused;
        set
        {
            if (isPaused == value) return;
            isPaused = value;
            OnPauseChanged?.Invoke(isPaused);
        }
    }

    public event Action OnNewDay;
    public UnityEvent OnNewDayUnityEvent;

    /* Fires when IsPaused changes. */
    public event Action<bool> OnPauseChanged;

    private float timer = 0f;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    private void Update()
    {
        if (IsPaused) return;

        timer += Time.deltaTime;
        TimeOfDay = timer / realSecondsPerDay;

        float totalHours = dayStartHour + TimeOfDay * 24;
        CurrentHour = Mathf.FloorToInt(totalHours) % 24;
        CurrentMinute = Mathf.FloorToInt((totalHours % 1f) * 60f);

        if (timer >= realSecondsPerDay)
        {
            timer -= realSecondsPerDay;
            CurrentDay++;
            OnNewDay?.Invoke();
            OnNewDayUnityEvent?.Invoke();
            Debug.Log("[GameClock] Day " + CurrentDay + " started.");
        }
    }

    /* Skips to the next morning and runs the new-day events. */
    public void SkipToNextMorning()
    {
        timer = 0f;
        TimeOfDay = 0f;
        CurrentHour = dayStartHour;
        CurrentMinute = 0;
        CurrentDay++;
        OnNewDay?.Invoke();
        OnNewDayUnityEvent?.Invoke();
        Debug.Log("[GameClock] Skipped ahead to Day " + CurrentDay + ".");
    }

    public string GetTimeString()
    {
        if (0 <= CurrentHour && CurrentHour < 12)
        {
            return CurrentHour.ToString("D2") + ":" + CurrentMinute.ToString("D2") + "AM";
        }
        else
        {
            return CurrentHour.ToString("D2") + ":" + CurrentMinute.ToString("D2") + "PM";
        }

        /*return CurrentHour.ToString("D2") + ":" + CurrentMinute.ToString("D2");*/
    }

    public string GetDayString()
    {
        return "Day " + CurrentDay;
    }
}