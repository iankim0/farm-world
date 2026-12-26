using System.Runtime.Serialization;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(Rigidbody2D))]
public class PlayerController : MonoBehaviour
{
    [Header("Movement")]
    [SerializeField] private float moveSpeed = 4f;
    [SerializeField] private float sprintMultiplier = 1.2f;
    [Header("Input")]
    [SerializeField] private InputActionReference moveAction;
    [SerializeField] private InputActionReference sprintAction;
    [Header("Visuals")]
    [SerializeField] private Transform facingIndicator;
    [SerializeField] private float indicatorDistance = 0.6f;
    private Rigidbody2D rb;
    private Vector2 moveInput;
    private bool isSprinting;
    // Which way the player faces: up, down, left or right
    // Farming tools will use this to pick the tile in front of the player
    public Vector2Int Facing { get; private set; } = Vector2Int.down;

    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
    }

    private void OnEnable()
    {
        moveAction.action.Enable();
        sprintAction.action.Enable();
    }

    private void OnDisable()
    {
        moveAction.action.Disable();
        sprintAction.action.Disable();
    }

    private void Update()
    {
        // Later, only the owning player will call this
        ReadInput();
        UpdateFacingIndicator();
    }

    private void FixedUpdate()
    {
        Move();
    }

    private void ReadInput()
    {
        moveInput = moveAction.action.ReadValue<Vector2>();
        isSprinting = sprintAction.action.IsPressed();

        if (moveInput.sqrMagnitude > 0.01f)
            Facing = SnapToFourDirections(moveInput);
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

        // The Triangle sprite points up by default, so turn it to match the facing direction.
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