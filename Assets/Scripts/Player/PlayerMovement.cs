using UnityEngine;

[RequireComponent(typeof(CharacterController))]
[RequireComponent(typeof(PlayerInputReader))]
public class PlayerMovement : MonoBehaviour
{
    [SerializeField] private float moveSpeed = 4f;
    [SerializeField] private float sprintSpeed = 6.5f;
    [SerializeField] private float crouchSpeed = 2.2f;
    [SerializeField, Min(0f)] private float acceleration = 9f;
    [SerializeField, Min(0f)] private float deceleration = 14f;

    [SerializeField] private float gravity = -20f;

    private CharacterController characterController;
    private PlayerInputReader inputReader;

    private float verticalVelocity;
    private Vector3 planarVelocity;

    internal float WalkSpeed => moveSpeed;
    internal float SprintSpeed => sprintSpeed;

    private void Awake()
    {
        characterController =
            GetComponent<CharacterController>();

        inputReader =
            GetComponent<PlayerInputReader>();
    }

    private void OnEnable() => EquipmentActorContacts.RefreshActor(characterController);

    private void OnDisable()
    {
        planarVelocity = Vector3.zero;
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

        float currentSpeed = moveSpeed;

        if (inputReader.CrouchIsPressed)
        {
            currentSpeed = crouchSpeed;
        }
        else if (inputReader.SprintIsPressed)
        {
            currentSpeed = sprintSpeed;
        }

        if (characterController.isGrounded &&
            verticalVelocity < 0f)
        {
            verticalVelocity = -2f;
        }

        verticalVelocity += gravity * Time.deltaTime;

        Vector3 target = horizontalMovement * currentSpeed;
        float rate = Vector3.Dot(planarVelocity, target) < planarVelocity.sqrMagnitude
            ? deceleration : acceleration;
        planarVelocity = inputReader.GameplayBlocked || rate <= 0f
            ? target : Vector3.MoveTowards(planarVelocity, target, rate * Time.deltaTime);
        Vector3 velocity = planarVelocity;
        velocity.y = verticalVelocity;

        CollisionFlags contacts = characterController.Move(velocity * Time.deltaTime);
        if ((contacts & CollisionFlags.Sides) != 0)
            planarVelocity = Vector3.ProjectOnPlane(characterController.velocity, Vector3.up);
    }
}
