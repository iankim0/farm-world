using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

// One inventory slot. Count 0 means empty.
public struct ItemStack : INetworkSerializeByMemcpy, IEquatable<ItemStack>
{
    public short ItemId;
    public short Count;

    public bool IsEmpty => Count <= 0;
    public static ItemStack Empty => default;

    public bool Equals(ItemStack other) => ItemId == other.ItemId && Count == other.Count;
}

public class PlayerInventory : NetworkBehaviour
{
    public const int SlotCount = 18;   // first 9 are the hotbar
    public const int HotbarSize = 9;

    // The inventory belonging to THIS game window's player.
    public static PlayerInventory Local { get; private set; }
    public static event Action<PlayerInventory> LocalPlayerReady;

    // Fires on every machine when slots or the selection change. The UI listens to this.
    public event Action Changed;

    [Serializable]
    private struct StartingStack
    {
        public ItemData item;
        public int count;
    }

    [Header("Starting items (for players new to this world)")]
    [SerializeField] private StartingStack[] startingItems;

    // The owner's permanent player ID. Set by the host, readable by everyone
    // (useful later for name tags).
    private readonly NetworkVariable<FixedString64Bytes> playerId = new();

    public string PlayerId => playerId.Value.ToString();

    // Host only: kept so the inventory can still be stored after the network has shut down.
    private string hostSidePlayerId;

    // Only the host writes the slots.
    private NetworkList<ItemStack> slots;

    // Only the owner writes the selection. Synced so the other player
    // can later see what you're holding.
    private readonly NetworkVariable<byte> selectedSlot = new(
        0,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Owner);

    public int SelectedSlot => selectedSlot.Value;

    public ItemData SelectedItem
    {
        get
        {
            ItemStack stack = GetSlot(SelectedSlot);
            return stack.IsEmpty ? null : ItemDatabase.Instance.Get(stack.ItemId);
        }
    }

    private void Awake()
    {
        // NetworkLists must be created before the object spawns.
        slots = new NetworkList<ItemStack>();
    }

    public override void OnNetworkSpawn()
    {
        slots.OnListChanged += OnSlotsChanged;
        selectedSlot.OnValueChanged += OnSelectedChanged;

        if (IsServer && slots.Count == 0) SetUpOnHost();

        if (IsOwner)
        {
            Local = this;
            LocalPlayerReady?.Invoke(this);
        }
    }

    public override void OnNetworkDespawn()
    {
        slots.OnListChanged -= OnSlotsChanged;
        selectedSlot.OnValueChanged -= OnSelectedChanged;
        if (Local == this) Local = null;

        // The player is leaving (or the session is ending): hand their items to the
        // save manager before this object is destroyed, so they're in the next save.
        if (!string.IsNullOrEmpty(hostSidePlayerId) && SaveManager.Instance != null)
            SaveManager.Instance.StorePlayer(hostSidePlayerId, CaptureSlots());
    }

    // Host only: work out who this is, then restore their saved items or give starting items.
    private void SetUpOnHost()
    {
        for (int i = 0; i < SlotCount; i++) slots.Add(ItemStack.Empty);

        string id = ConnectionHandler.Instance != null ? ConnectionHandler.Instance.GetPlayerId(OwnerClientId) : null;
        if (string.IsNullOrEmpty(id))
        {
            Debug.LogWarning($"[Inventory] No player ID for client {OwnerClientId}. Their inventory won't be saved.");
            GiveStartingItems();
            return;
        }

        hostSidePlayerId = id;
        playerId.Value = id;

        List<SlotSaveData> saved = SaveManager.Instance != null ? SaveManager.Instance.GetPlayerSlots(id) : null;
        if (saved != null)
        {
            RestoreSlots(saved);
            Debug.Log($"[Inventory] Restored saved items for player {id}");
        }
        else
        {
            GiveStartingItems();
            Debug.Log($"[Inventory] Player {id} is new to this world, gave starting items");
        }
    }

    private void GiveStartingItems()
    {
        foreach (StartingStack s in startingItems)
        {
            if (s.item != null) TryAdd(s.item, s.count);
        }
    }

    // ---------- Saving (host only) ----------

    public List<SlotSaveData> CaptureSlots()
    {
        var list = new List<SlotSaveData>(slots.Count);

        foreach (ItemStack s in slots)
        {
            ItemData item = s.IsEmpty ? null : ItemDatabase.Instance.Get(s.ItemId);

            if (item != null && string.IsNullOrEmpty(item.id))
                Debug.LogWarning($"[Save] Item '{item.name}' has no Id, so it can't be saved. Set its Id field.");

            bool saveable = item != null && !string.IsNullOrEmpty(item.id);
            list.Add(new SlotSaveData
            {
                itemId = saveable ? item.id : "",
                count = saveable ? s.Count : 0
            });
        }

        return list;
    }

    private void RestoreSlots(List<SlotSaveData> saved)
    {
        for (int i = 0; i < slots.Count; i++)
        {
            SlotSaveData s = i < saved.Count ? saved[i] : null;
            if (s == null || string.IsNullOrEmpty(s.itemId) || s.count <= 0)
            {
                slots[i] = ItemStack.Empty;
                continue;
            }

            int index = ItemDatabase.Instance.IndexOfId(s.itemId);
            if (index < 0)
            {
                Debug.LogWarning($"[Save] Unknown item '{s.itemId}' in slot {i}, dropping it");
                slots[i] = ItemStack.Empty;
                continue;
            }

            slots[i] = new ItemStack { ItemId = (short)index, Count = (short)s.count };
        }
    }

    private void Update()
    {
        if (!IsOwner) return;
        HandleHotbarInput();
    }

    public ItemStack GetSlot(int index)
    {
        if (index < 0 || index >= slots.Count) return ItemStack.Empty;
        return slots[index];
    }

    // ---------- Host only ----------

    // Adds items, topping up existing stacks first. Returns how many did NOT fit.
    public int TryAdd(ItemData item, int count)
    {
        if (!IsServer) return count;

        int id = ItemDatabase.Instance.IndexOf(item);
        if (id < 0)
        {
            Debug.LogWarning($"{item.name} is not in the ItemDatabase, so it can't be added to an inventory.");
            return count;
        }

        // 1. Top up stacks of the same item.
        for (int i = 0; i < slots.Count && count > 0; i++)
        {
            ItemStack s = slots[i];
            if (s.IsEmpty || s.ItemId != id || s.Count >= item.maxStack) continue;

            int add = Mathf.Min(count, item.maxStack - s.Count);
            s.Count += (short)add;
            slots[i] = s;
            count -= add;
        }

        // 2. Use empty slots.
        for (int i = 0; i < slots.Count && count > 0; i++)
        {
            if (!slots[i].IsEmpty) continue;

            int add = Mathf.Min(count, item.maxStack);
            slots[i] = new ItemStack { ItemId = (short)id, Count = (short)add };
            count -= add;
        }

        return count;
    }

    public bool CanFit(ItemData item, int count)
    {
        int id = ItemDatabase.Instance.IndexOf(item);
        int space = 0;

        foreach (ItemStack s in slots)
        {
            if (s.IsEmpty) space += item.maxStack;
            else if (s.ItemId == id) space += item.maxStack - s.Count;
        }

        return space >= count;
    }

    public bool TryRemoveFromSlot(int index, int count)
    {
        if (!IsServer) return false;

        ItemStack s = GetSlot(index);
        if (s.IsEmpty || s.Count < count) return false;

        s.Count -= (short)count;
        slots[index] = s.Count > 0 ? s : ItemStack.Empty;
        return true;
    }

    // ---------- Owner only ----------

    private void HandleHotbarInput()
    {
        var keyboard = Keyboard.current;
        if (keyboard != null)
        {
            for (int i = 0; i < HotbarSize; i++)
            {
                if (keyboard[Key.Digit1 + i].wasPressedThisFrame)
                {
                    Select(i);
                    return;
                }
            }
        }

        var mouse = Mouse.current;
        if (mouse != null)
        {
            float scroll = mouse.scroll.ReadValue().y;
            if (scroll < 0f) Select((SelectedSlot + 1) % HotbarSize);
            else if (scroll > 0f) Select((SelectedSlot - 1 + HotbarSize) % HotbarSize);
        }
    }

    private void Select(int index)
    {
        if (index != selectedSlot.Value) selectedSlot.Value = (byte)index;
    }

    private void OnSlotsChanged(NetworkListEvent<ItemStack> change) => Changed?.Invoke();
    private void OnSelectedChanged(byte oldValue, byte newValue) => Changed?.Invoke();
}