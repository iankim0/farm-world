using UnityEngine;

public interface IInteractable
{
    float HoldDuration { get; }
    bool CanInteract();
    void RequestInteract();
}
