using UnityEngine;

[RequireComponent(typeof(CharacterController))]
[RequireComponent(typeof(PlayerInputReader))]
public class PlayerMovement : MonoBehaviour
{
    [SerializeField] private float moveSpeed = 4f;
    [SerializeField] private float sprintSpeed = 6.5f;
    [SerializeField] private float crouchSpeed = 2.2f;

    [SerializeField] private float gravity = -20f;
    [SerializeField] private AudioClip exhaustionBreath;

    private readonly SprintStamina stamina = new();
    private CharacterController characterController;
    private PlayerInputReader inputReader;
    private PlayerCrouch crouch;

    private float verticalVelocity;

    internal float WalkSpeed => moveSpeed;
    internal float SprintSpeed => sprintSpeed;

    private void Awake()
    {
        characterController =
            GetComponent<CharacterController>();

        inputReader =
            GetComponent<PlayerInputReader>();
        crouch = GetComponent<PlayerCrouch>();
    }

    private void OnEnable() => EquipmentActorContacts.RefreshActor(characterController);

    private void OnDisable()
    {
        verticalVelocity = 0f;
    }

    private void Update()
    {
        Vector2 input = inputReader.MoveInput;

        Vector3 horizontalMovement =
            transform.right * input.x +
            transform.forward * input.y;

        if (horizontalMovement.sqrMagnitude > 1f)
        {
            horizontalMovement.Normalize();
        }

        bool blocked = inputReader.GameplayBlocked;
        bool crouching = inputReader.CrouchIsPressed || (crouch != null && crouch.IsCrouched);
        bool grounded = characterController.isGrounded;
        bool sprinting = !blocked && grounded && !crouching && stamina.CanSprint &&
            inputReader.SprintIsPressed && horizontalMovement.sqrMagnitude > 0.0001f;
        float currentSpeed = crouching ? crouchSpeed : sprinting ? sprintSpeed : moveSpeed;

        if (grounded && verticalVelocity < 0f) verticalVelocity = -2f;
        float seconds = Time.deltaTime;
        verticalVelocity += gravity * seconds;

        Vector3 velocity = blocked ? Vector3.zero : horizontalMovement * currentSpeed;
        velocity.y = verticalVelocity;
        Vector3 before = transform.position;
        characterController.Move(velocity * seconds);
        if (blocked) return;

        Vector3 travel = transform.position - before;
        travel.y = 0f;
        if (stamina.Advance(seconds, sprinting && travel.sqrMagnitude > 0.00000001f))
            WorldAudio.Play(exhaustionBreath, transform.position, 0.68f, spatial: false);
    }
}
