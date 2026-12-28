using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(PlayerController))]
public class PlayerInteractor : NetworkBehaviour
{
    [Header("Input")]
    [SerializeField] private InputActionReference interactAction;

    [Header("Detection")]
    [SerializeField] private float reach = 0.7f;          // how far in front to look
    [SerializeField] private float detectRadius = 0.3f;
    [SerializeField] private LayerMask interactableLayers;

    [Header("Progress bar")]
    [SerializeField] private GameObject progressBarRoot;
    [SerializeField] private Transform progressBarFill;

    private PlayerController controller;
    private PlayerInventory inventory;
    private IInteractable target;
    private float holdTime;
    private bool waitForRelease;
    private int lastSlot = -1;

    private void Awake()
    {
        controller = GetComponent<PlayerController>();
        inventory = GetComponent<PlayerInventory>();
    }

    public override void OnNetworkSpawn()
    {
        progressBarRoot.SetActive(false);
        if (IsOwner) interactAction.action.Enable();
    }

    public override void OnNetworkDespawn()
    {
        if (IsOwner) interactAction.action.Disable();
    }

    private void Update()
    {
        if (!IsOwner) return;

        bool holding = interactAction.action.IsPressed();

        IInteractable newTarget = FindTarget();
        if (newTarget != target)
        {
            target = newTarget;
            holdTime = 0f;
        }
        if (inventory.SelectedSlot != lastSlot)
        {
            lastSlot = inventory.SelectedSlot;
            holdTime = 0f; 
        }

        bool canUse = target != null && target.CanInteract(inventory);

        // Just finished an action: hide the bar until the player lets go.
        // This also hides it while the host's answer is on its way.
        if (waitForRelease)
        {
            if (!holding) waitForRelease = false;
            holdTime = 0f;
            SetProgressBar(false, 0f);
            return;
        }

        // Nothing usable in front of the player: no bar.
        if (!canUse)
        {
            holdTime = 0f;
            SetProgressBar(false, 0f);
            return;
        }

        // Something usable, but not holding: show the empty bar as a prompt.
        if (!holding)
        {
            holdTime = 0f;
            SetProgressBar(true, 0f);
            return;
        }

        // Holding: fill the bar.
        float duration = target.GetHoldDuration(inventory);
        holdTime += Time.deltaTime;
        SetProgressBar(true, holdTime / duration);

        if (holdTime >= duration)
        {
            target.RequestInteract(inventory);
            waitForRelease = true;
            holdTime = 0f;
            SetProgressBar(false, 0f);
        }
    }

    private IInteractable FindTarget()
    {
        Vector2 point = (Vector2)transform.position + (Vector2)controller.Facing * reach;
        Collider2D hit = Physics2D.OverlapCircle(point, detectRadius, interactableLayers);
        return hit != null ? hit.GetComponentInParent<IInteractable>() : null;
    }

    private void SetProgressBar(bool visible, float progress)
    {
        progressBarRoot.SetActive(visible);
        progressBarFill.localScale = new Vector3(Mathf.Clamp01(progress), 1f, 1f);
    }

    // Draws the detection circle in the Scene view so you can tune reach and radius.
    private void OnDrawGizmosSelected()
    {
        if (controller == null) controller = GetComponent<PlayerController>();
        Vector2 facing = Application.isPlaying ? (Vector2)controller.Facing : Vector2.down;
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere((Vector2)transform.position + facing * reach, detectRadius);
    }
}