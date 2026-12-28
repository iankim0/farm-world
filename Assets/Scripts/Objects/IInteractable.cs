using UnityEngine;

public interface IInteractable
{
    float GetHoldDuration(PlayerInventory inventory);
    bool CanInteract(PlayerInventory inventory);
    void RequestInteract(PlayerInventory inventory);
}
