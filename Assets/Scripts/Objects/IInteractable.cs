using UnityEngine;

public interface IInteractable
{
    float HoldDuration { get; }
    bool CanInteract(PlayerInventory inventory);
    void RequestInteract(PlayerInventory inventory);
}
