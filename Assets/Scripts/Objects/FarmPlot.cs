using System;
using Unity.Netcode;
using UnityEngine;
public enum PlotState : byte
{
    Untilled,
    Tilled,
    Planted
}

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

    [Header("Visuals")]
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

    public bool CanInteract(PlayerInventory inventory)
    {
        switch (data.Value.State)
        {
            case PlotState.Untilled: return true;
            case PlotState.Tilled: return IsPlantableSeed(inventory.SelectedItem);
            default: return IsReady;
        }
    }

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

    // Send what we saw AND which slot we're using, so the host knows exactly what we meant.
    public void RequestInteract(PlayerInventory inventory)
    {
        InteractRpc(data.Value.State, (byte)inventory.SelectedSlot);
    }

    [Rpc(SendTo.Server)]
    private void InteractRpc(PlotState expectedState, byte slot, RpcParams rpcParams = default)
    {
        PlayerInventory inventory = GetSenderInventory(rpcParams.Receive.SenderClientId);
        if (inventory == null) return;

        PlotData d = data.Value;
        if (d.State != expectedState) return;

        switch (d.State)
        {
            case PlotState.Untilled:
                d.State = PlotState.Tilled;
                break;

            case PlotState.Tilled:
            {
                ItemStack stack = inventory.GetSlot(slot);
                ItemData seed = stack.IsEmpty ? null : ItemDatabase.Instance.Get(stack.ItemId);
                if (!IsPlantableSeed(seed)) return;

                int cropId = cropDatabase.IndexOf(seed.plantsCrop);
                if (cropId < 0) return;

                // Take the seed first; only plant if that worked.
                if (!inventory.TryRemoveFromSlot(slot, 1)) return;

                d.State = PlotState.Planted;
                d.CropId = (byte)cropId;
                d.DaysGrown = 0;
                break;
            }

            case PlotState.Planted:
            {
                if (!IsReady) return;

                CropData crop = CurrentCrop;
                if (crop.harvestItem != null)
                {
                    // Inventory full: leave the crop in the ground instead of losing it.
                    if (!inventory.CanFit(crop.harvestItem, crop.harvestAmount)) return;
                    inventory.TryAdd(crop.harvestItem, crop.harvestAmount);
                }

                d = new PlotData { State = PlotState.Tilled };
                break;
            }
        }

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

    private static bool IsPlantableSeed(ItemData item) =>
        item != null && item.type == ItemType.Seed && item.plantsCrop != null;

    // Returns the sender's inventory, or null if they aren't close enough.
    private PlayerInventory GetSenderInventory(ulong senderId)
    {
        if (!NetworkManager.ConnectedClients.TryGetValue(senderId, out var client)) return null;
        if (client.PlayerObject == null) return null;

        float distance = Vector2.Distance(client.PlayerObject.transform.position, transform.position);
        if (distance > maxInteractDistance) return null;

        return client.PlayerObject.GetComponent<PlayerInventory>();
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

        float growth = Mathf.Clamp01((float)d.DaysGrown / crop.daysToGrow);
        float size = Mathf.Lerp(0.25f, 0.75f, growth);
        cropRenderer.transform.localScale = new Vector3(size, size, 1f);
        cropRenderer.color = growth >= 1f ? crop.ripeColor : crop.growingColor;
    }
}