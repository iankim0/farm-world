using System;
using Unity.Netcode;
using UnityEngine;

public enum PlotState : byte
{
    Untilled,
    Tilled,
    Planted
}

public enum PlotAction : byte
{
    None,
    Till,
    Water,
    Plant,
    Harvest
}

public struct PlotData : INetworkSerializeByMemcpy, IEquatable<PlotData>
{
    public PlotState State;
    public byte CropId;
    public byte DaysGrown;
    public bool Watered;

    public bool Equals(PlotData other) =>
        State == other.State &&
        CropId == other.CropId &&
        DaysGrown == other.DaysGrown &&
        Watered == other.Watered;
}

public class FarmPlot : NetworkBehaviour, IInteractable
{
    [Header("Hold times")]
    [SerializeField] private float tillDuration = 1f;
    [SerializeField] private float waterDuration = 0.6f;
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
    [SerializeField] private Color wateredColor = new(0.28f, 0.18f, 0.1f);

    private readonly NetworkVariable<PlotData> data = new();

    // ---------- The rules, shared by client and host ----------

    // Given a plot and what the player holds, what would happen?
    private PlotAction GetAction(PlotData d, ItemData held)
    {
        // Ripe crops can be picked with anything in hand.
        if (IsReady(d)) return PlotAction.Harvest;

        ToolType tool = held != null ? held.tool : ToolType.None;

        switch (d.State)
        {
            case PlotState.Untilled:
                return tool == ToolType.Hoe ? PlotAction.Till : PlotAction.None;

            case PlotState.Tilled:
                if (tool == ToolType.WateringCan && !d.Watered) return PlotAction.Water;
                if (IsPlantableSeed(held)) return PlotAction.Plant;
                return PlotAction.None;

            case PlotState.Planted:
                if (tool == ToolType.WateringCan && !d.Watered) return PlotAction.Water;
                return PlotAction.None;
        }

        return PlotAction.None;
    }

    private float DurationFor(PlotAction action) => action switch
    {
        PlotAction.Till => tillDuration,
        PlotAction.Water => waterDuration,
        PlotAction.Plant => plantDuration,
        PlotAction.Harvest => harvestDuration,
        _ => 0f
    };

    private bool IsReady(PlotData d)
    {
        if (d.State != PlotState.Planted) return false;
        CropData crop = cropDatabase.Get(d.CropId);
        return crop != null && d.DaysGrown >= crop.daysToGrow;
    }

    private static bool IsPlantableSeed(ItemData item) =>
        item != null && item.type == ItemType.Seed && item.plantsCrop != null;

    // ---------- IInteractable (runs on the player's own machine) ----------

    public float GetHoldDuration(PlayerInventory inventory) =>
        DurationFor(GetAction(data.Value, inventory.SelectedItem));

    public bool CanInteract(PlayerInventory inventory) =>
        GetAction(data.Value, inventory.SelectedItem) != PlotAction.None;

    // Tell the host exactly what we meant: this action, using this slot.
    public void RequestInteract(PlayerInventory inventory)
    {
        PlotAction action = GetAction(data.Value, inventory.SelectedItem);
        if (action == PlotAction.None) return;

        InteractRpc(action, (byte)inventory.SelectedSlot);
    }

    // ---------- Network lifecycle ----------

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

    // ---------- Host only ----------

    [Rpc(SendTo.Server)]
    private void InteractRpc(PlotAction requestedAction, byte slot, RpcParams rpcParams = default)
    {
        PlayerInventory inventory = GetSenderInventory(rpcParams.Receive.SenderClientId);
        if (inventory == null) return;

        ItemStack stack = inventory.GetSlot(slot);
        ItemData held = stack.IsEmpty ? null : ItemDatabase.Instance.Get(stack.ItemId);

        PlotData d = data.Value;

        // Re-run the rules with the host's up to date data.
        // If the answer changed since the player started holding, the request is stale.
        if (GetAction(d, held) != requestedAction) return;

        switch (requestedAction)
        {
            case PlotAction.Till:
                d.State = PlotState.Tilled;
                break;

            case PlotAction.Water:
                d.Watered = true;
                break;

            case PlotAction.Plant:
            {
                int cropId = cropDatabase.IndexOf(held.plantsCrop);
                if (cropId < 0) return;
                if (!inventory.TryRemoveFromSlot(slot, 1)) return;

                d.State = PlotState.Planted;
                d.CropId = (byte)cropId;
                d.DaysGrown = 0;
                // Watered stays as it was: planting into wet soil counts.
                break;
            }

            case PlotAction.Harvest:
            {
                CropData crop = cropDatabase.Get(d.CropId);
                if (crop.harvestItem != null)
                {
                    if (!inventory.CanFit(crop.harvestItem, crop.harvestAmount)) return;
                    inventory.TryAdd(crop.harvestItem, crop.harvestAmount);
                }

                d = new PlotData { State = PlotState.Tilled };
                break;
            }

            default:
                return;
        }

        data.Value = d;
    }

    private void OnNewDay(int day)
    {
        PlotData d = data.Value;

        // Crops only grow if they were watered yesterday.
        if (d.State == PlotState.Planted && d.Watered && !IsReady(d))
            d.DaysGrown++;

        // All soil dries out overnight.
        d.Watered = false;

        data.Value = d;
    }

    private PlayerInventory GetSenderInventory(ulong senderId)
    {
        if (!NetworkManager.ConnectedClients.TryGetValue(senderId, out var client)) return null;
        if (client.PlayerObject == null) return null;

        float distance = Vector2.Distance(client.PlayerObject.transform.position, transform.position);
        if (distance > maxInteractDistance) return null;

        return client.PlayerObject.GetComponent<PlayerInventory>();
    }

    // ---------- Saving (host only) ----------

    // This plot's permanent ID: its position on the grid.
    public Vector2Int Cell => Vector2Int.RoundToInt(transform.position);

    // Snapshot this plot for the save file.
    public PlotSaveData CaptureState()
    {
        PlotData d = data.Value;
        CropData crop = d.State == PlotState.Planted ? cropDatabase.Get(d.CropId) : null;

        return new PlotSaveData
        {
            x = Cell.x,
            y = Cell.y,
            state = d.State,
            cropId = crop != null ? crop.id : "",
            daysGrown = d.DaysGrown,
            watered = d.Watered
        };
    }

    // Put this plot back the way the save file says.
    public void RestoreState(PlotSaveData s)
    {
        if (!IsServer) return;

        PlotData d = new PlotData
        {
            State = s.state,
            DaysGrown = (byte)s.daysGrown,
            Watered = s.watered
        };

        if (s.state == PlotState.Planted)
        {
            int cropIndex = cropDatabase.IndexOfId(s.cropId);
            if (cropIndex < 0)
            {
                // The save mentions a crop that no longer exists: keep the soil, drop the crop.
                Debug.LogWarning($"[Save] Unknown crop '{s.cropId}' at {Cell}, leaving the soil tilled");
                d = new PlotData { State = PlotState.Tilled };
            }
            else
            {
                d.CropId = (byte)cropIndex;
            }
        }

        // Setting the NetworkVariable syncs the loaded state to the client too.
        data.Value = d;
    }

    // ---------- Visuals (every machine) ----------

    private void OnDataChanged(PlotData oldData, PlotData newData)
    {
        ApplyVisual(newData);
    }

    private void ApplyVisual(PlotData d)
    {
        if (d.State == PlotState.Untilled) soilRenderer.color = untilledColor;
        else soilRenderer.color = d.Watered ? wateredColor : tilledColor;

        CropData crop = d.State == PlotState.Planted ? cropDatabase.Get(d.CropId) : null;
        cropRenderer.enabled = crop != null;
        if (crop == null) return;

        float growth = Mathf.Clamp01((float)d.DaysGrown / crop.daysToGrow);
        float size = Mathf.Lerp(0.25f, 0.75f, growth);
        cropRenderer.transform.localScale = new Vector3(size, size, 1f);
        cropRenderer.color = growth >= 1f ? crop.ripeColor : crop.growingColor;
    }
}