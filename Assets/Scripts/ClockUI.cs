using TMPro;
using UnityEngine;

public class ClockUI : MonoBehaviour
{
    [SerializeField] private TMP_Text label;

    private void OnEnable() => GameClock.TimeChanged += UpdateLabel;
    private void OnDisable() => GameClock.TimeChanged -= UpdateLabel;

    private void UpdateLabel(int totalMinutes)
    {
        int day = totalMinutes / GameClock.MinutesPerDay + 1;
        int hour = totalMinutes % GameClock.MinutesPerDay / 60;
        int minute = totalMinutes % 60;

        string ampm = hour < 12 ? "AM" : "PM";
        int displayHour = hour % 12 == 0 ? 12 : hour % 12;

        label.text = $"Day {day}   {displayHour}:{minute:00} {ampm}";
    }
}