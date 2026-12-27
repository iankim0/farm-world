using System;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Serialization;

public enum PlotState : byte
{
    Untilled,
    Tilled,
    Planted
}

// Everything about one plot, synced as a single value.
public struct PlotData : INetworkSerializeByMemcpy, IEquatable<PlotData>
{
    public PlotState State;
    public byte CropId;
    public byte DaysGrown;

    public bool Equals(PlotData other) =>
        State == other.State && CropId == other.CropId && DaysGrown == other.DaysGrown;
}

public class FarmPlot : NetworkBehaviour, IInteractable
{
    [Header("Timing")]
    [SerializeField] private float tillDuration = 1f;
    [SerializeField] private float plantDuration = 0.5f;
    [SerializeField] private float harvestDuration = 0.5f;
    [SerializeField] private float maxInteractDistance = 1.5f;

    [Header("Crops")]
    [SerializeField] private CropDatabase cropDatabase;
    [SerializeField] private int seedToPlant = 0;   // temporary until there's an inventory

    [Header("Visuals")]
    [FormerlySerializedAs("spriteRenderer")]
    [SerializeField] private SpriteRenderer soilRenderer;
    [SerializeField] private SpriteRenderer cropRenderer;
    [SerializeField] private Color untilledColor = new(0.45f, 0.75f, 0.35f);
    [SerializeField] private Color tilledColor = new(0.45f, 0.3f, 0.15f);

    private readonly NetworkVariable<PlotData> data = new();

    private CropData CurrentCrop =>
        data.Value.State == PlotState.Planted ? cropDatabase.Get(data.Value.CropId) : null;

    private bool IsReady => CurrentCrop != null && data.Value.DaysGrown >= CurrentCrop.daysToGrow;

    public float HoldDuration => data.Value.State switch
    {
        PlotState.Untilled => tillDuration,
        PlotState.Tilled => plantDuration,
        _ => harvestDuration
    };

    // A growing crop can't be touched; everything else can.
    public bool CanInteract() => data.Value.State != PlotState.Planted || IsReady;

    public override void OnNetworkSpawn()
    {
        data.OnValueChanged += OnDataChanged;
        if (IsServer) GameClock.NewDayStarted += OnNewDay;

        ApplyVisual(data.Value);
    }

    public override void OnNetworkDespawn()
    {
        data.OnValueChanged -= OnDataChanged;
        GameClock.NewDayStarted -= OnNewDay;
    }

    // Send the state we SAW, so the host knows what we meant to do.
    public void RequestInteract() => InteractRpc(data.Value.State);

    [Rpc(SendTo.Server)]
    private void InteractRpc(PlotState expectedState, RpcParams rpcParams = default)
    {
        if (!IsSenderInRange(rpcParams.Receive.SenderClientId)) return;

        PlotData d = data.Value;

        // The plot changed since this player started holding. Ignore the stale request.
        if (d.State != expectedState) return;

        switch (d.State)
        {
            case PlotState.Untilled:
                d.State = PlotState.Tilled;
                break;

            case PlotState.Tilled:
                if (cropDatabase.Get(seedToPlant) == null) return;
                d.State = PlotState.Planted;
                d.CropId = (byte)seedToPlant;
                d.DaysGrown = 0;
                break;

            case PlotState.Planted:
                if (!IsReady) return;
                Debug.Log($"Harvested {CurrentCrop.displayName}");   // goes to the inventory later
                d = new PlotData { State = PlotState.Tilled };
                break;
        }

        // Structs must be written back whole so the change gets synced.
        data.Value = d;
    }

    // Host only.
    private void OnNewDay(int day)
    {
        if (data.Value.State != PlotState.Planted || IsReady) return;

        PlotData d = data.Value;
        d.DaysGrown++;
        data.Value = d;
    }

    private bool IsSenderInRange(ulong senderId)
    {
        if (!NetworkManager.ConnectedClients.TryGetValue(senderId, out var client)) return false;
        if (client.PlayerObject == null) return false;

        float distance = Vector2.Distance(client.PlayerObject.transform.position, transform.position);
        return distance <= maxInteractDistance;
    }

    private void OnDataChanged(PlotData oldData, PlotData newData)
    {
        ApplyVisual(newData);
    }

    private void ApplyVisual(PlotData d)
    {
        soilRenderer.color = d.State == PlotState.Untilled ? untilledColor : tilledColor;

        CropData crop = d.State == PlotState.Planted ? cropDatabase.Get(d.CropId) : null;
        cropRenderer.enabled = crop != null;
        if (crop == null) return;

        // Placeholder: the circle grows each day and changes color when ripe.
        float growth = Mathf.Clamp01((float)d.DaysGrown / crop.daysToGrow);
        float size = Mathf.Lerp(0.25f, 0.75f, growth);
        cropRenderer.transform.localScale = new Vector3(size, size, 1f);
        cropRenderer.color = growth >= 1f ? crop.ripeColor : crop.growingColor;
    }
}