using UnityEngine;

public class HotbarUI : MonoBehaviour
{
    [SerializeField] private HotbarSlotUI[] slots;   // the 9 slots, left to right

    private PlayerInventory inventory;

    private void OnEnable()
    {
        PlayerInventory.LocalPlayerReady += Bind;
        if (PlayerInventory.Local != null) Bind(PlayerInventory.Local);
    }

    private void OnDisable()
    {
        PlayerInventory.LocalPlayerReady -= Bind;
        Unbind();
    }

    private void Bind(PlayerInventory inv)
    {
        Unbind();
        inventory = inv;
        inventory.Changed += Refresh;
        Refresh();
    }

    private void Unbind()
    {
        if (inventory != null) inventory.Changed -= Refresh;
        inventory = null;
    }

    private void Refresh()
    {
        if (inventory == null) return;

        for (int i = 0; i < slots.Length; i++)
        {
            ItemStack stack = inventory.GetSlot(i);
            ItemData item = stack.IsEmpty ? null : ItemDatabase.Instance.Get(stack.ItemId);
            slots[i].Show(item, stack.Count, i == inventory.SelectedSlot);
        }
    }
}