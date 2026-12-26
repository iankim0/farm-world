using Unity.Cinemachine;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(Rigidbody2D))]
public class PlayerController : NetworkBehaviour
{
    [Header("Movement")]
    [SerializeField] private float moveSpeed = 4f;
    [SerializeField] private float sprintMultiplier = 1.6f;

    [Header("Input")]
    [SerializeField] private InputActionReference moveAction;
    [SerializeField] private InputActionReference sprintAction;

    [Header("Visuals")]
    [SerializeField] private Transform facingIndicator;
    [SerializeField] private float indicatorDistance = 0.6f;

    private Rigidbody2D rb;
    private Vector2 moveInput;
    private bool isSprinting;

    // Synced to everyone, but only the owner can change it.
    // The other player's arrow points the right way on your screen too.
    private readonly NetworkVariable<Vector2Int> facing = new(
        Vector2Int.down,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Owner);

    public Vector2Int Facing => facing.Value;

    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
    }

    // Runs when this player appears on the network (instead of Start).
    public override void OnNetworkSpawn()
    {
        if (!IsOwner) return;

        moveAction.action.Enable();
        sprintAction.action.Enable();

        // Spread players apart so they don't spawn on top of each other.
        Vector2 spawnPos = new Vector2(OwnerClientId * 1.5f, 0f);
        rb.position = spawnPos;
        transform.position = spawnPos;

        // Each game window follows its own player.
        var cam = FindFirstObjectByType<CinemachineCamera>();
        if (cam != null) cam.Follow = transform;
    }

    public override void OnNetworkDespawn()
    {
        if (!IsOwner) return;

        moveAction.action.Disable();
        sprintAction.action.Disable();
    }

    private void Update()
    {
        if (IsOwner) ReadInput();

        // Everyone updates every player's arrow from the synced value.
        UpdateFacingIndicator();
    }

    private void FixedUpdate()
    {
        if (!IsOwner) return;
        Move();
    }

    private void ReadInput()
    {
        moveInput = moveAction.action.ReadValue<Vector2>();
        isSprinting = sprintAction.action.IsPressed();

        if (moveInput.sqrMagnitude > 0.01f)
        {
            Vector2Int newFacing = SnapToFourDirections(moveInput);

            // Only send over the network when it actually changes.
            if (newFacing != facing.Value) facing.Value = newFacing;
        }
    }

    private void Move()
    {
        float speed = isSprinting ? moveSpeed * sprintMultiplier : moveSpeed;
        rb.linearVelocity = Vector2.ClampMagnitude(moveInput, 1f) * speed;
    }

    private void UpdateFacingIndicator()
    {
        if (facingIndicator == null) return;

        Vector2 dir = Facing;
        facingIndicator.localPosition = dir * indicatorDistance;

        float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f;
        facingIndicator.localRotation = Quaternion.Euler(0f, 0f, angle);
    }

    private static Vector2Int SnapToFourDirections(Vector2 input)
    {
        if (Mathf.Abs(input.x) > Mathf.Abs(input.y))
            return new Vector2Int(input.x > 0 ? 1 : -1, 0);

        return new Vector2Int(0, input.y > 0 ? 1 : -1);
    }
}