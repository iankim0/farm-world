using System;
using Unity.Netcode;
using UnityEngine;

public class GameClock : NetworkBehaviour
{
    public const int MinutesPerDay = 24 * 60;

    // Host only: a new day began. Gameplay (crop growth) listens to this.
    public static event Action<int> NewDayStarted;

    // Every machine: the time changed. UI listens to this.
    public static event Action<int> TimeChanged;

    public static GameClock Instance { get; private set; }

    [SerializeField] private float realSecondsPerGameMinute = 0.7f;
    [SerializeField] private int startHour = 6;

    // Total game minutes since the world began. Only the host writes it.
    private readonly NetworkVariable<int> totalMinutes = new();

    private float accumulator;

    public int Day => totalMinutes.Value / MinutesPerDay + 1;

    public int TotalMinutes => totalMinutes.Value;

    // Host only. Used when loading a save. Deliberately does NOT fire NewDayStarted,
    // because loading a save shouldn't make crops grow.
    public void SetTotalMinutes(int minutes)
    {
        if (!IsServer) return;
        totalMinutes.Value = minutes;
        accumulator = 0f;
    }

    public override void OnNetworkSpawn()
    {
        Instance = this;
        totalMinutes.OnValueChanged += OnTotalMinutesChanged;

        // Later this value will come from the cloud save instead.
        if (IsServer) totalMinutes.Value = startHour * 60;

        TimeChanged?.Invoke(totalMinutes.Value);
    }

    public override void OnNetworkDespawn()
    {
        totalMinutes.OnValueChanged -= OnTotalMinutesChanged;
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        if (!IsServer || !IsSpawned) return;

        accumulator += Time.deltaTime;
        while (accumulator >= realSecondsPerGameMinute)
        {
            accumulator -= realSecondsPerGameMinute;
            AdvanceMinutes(1);
        }
    }

    // Host only. Fires NewDayStarted once for every day boundary crossed.
    public void AdvanceMinutes(int minutes)
    {
        if (!IsServer) return;

        int oldDay = Day;
        totalMinutes.Value += minutes;

        for (int day = oldDay + 1; day <= Day; day++)
            NewDayStarted?.Invoke(day);
    }

    // For testing: jump to tomorrow morning.
    public void SkipToNextMorning()
    {
        if (!IsServer) return;

        int nextMorning = Day * MinutesPerDay + startHour * 60;
        AdvanceMinutes(nextMorning - totalMinutes.Value);
    }

    private void OnTotalMinutesChanged(int oldValue, int newValue)
    {
        TimeChanged?.Invoke(newValue);
    }
}