using UnityEngine;
using OverPeak.Input;
using OverPeakRecreation.Character;

namespace OverPeak.Player
{
    [RequireComponent(typeof(CharacterController))]
    public sealed class ThirdPersonMotor : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private PlayerInputReader input;
        [SerializeField] private Transform cameraTransform;
        [SerializeField] private CharacterAnimationDriver animationDriver;
        [SerializeField] private CapeClothSimulation cape;

        [Header("Ground movement")]
        [SerializeField, Min(0f)] private float moveSpeed = 5f;
        [SerializeField, Min(0f)] private float rotationSpeed = 12f;
        [SerializeField, Min(0f)] private float jumpHeight = 1.35f;
        [SerializeField] private float gravity = -24f;

        [Header("Flight")]
        [SerializeField] private float flightSpeed = 10f;
        [SerializeField] private float boostedFlightSpeed = 22f;
        [SerializeField] private float flightVerticalSpeed = 5f;
        [SerializeField] private float flightAcceleration = 5f;
        [SerializeField] private float flightTurnSpeed = 8f;
        [SerializeField] private float hoverGravity = -2f;

        private CharacterController controller;
        private Vector3 verticalVelocity;
        private Vector3 currentFlightVelocity;
        private bool flying;

        public bool IsFlying => flying;

        private void Awake()
        {
            controller = GetComponent<CharacterController>();
            if (input == null) input = GetComponent<PlayerInputReader>();
            if (cameraTransform == null && Camera.main != null) cameraTransform = Camera.main.transform;
            if (animationDriver == null) animationDriver = GetComponentInChildren<CharacterAnimationDriver>(true);
            if (cape == null) cape = GetComponentInChildren<CapeClothSimulation>(true);
        }

        private void Update()
        {
            if (input == null || cameraTransform == null) return;
            if (input.ConsumeFlightToggle()) ToggleFlight();

            Vector2 axes = Vector2.ClampMagnitude(input.Move, 1f);
            Vector3 cameraForward = cameraTransform.forward;
            Vector3 cameraRight = cameraTransform.right;
            Vector3 flatForward = Vector3.ProjectOnPlane(cameraForward, Vector3.up).normalized;
            Vector3 flatRight = Vector3.ProjectOnPlane(cameraRight, Vector3.up).normalized;
            Vector3 groundMove = Vector3.ClampMagnitude(flatForward * axes.y + flatRight * axes.x, 1f);

            if (flying) MoveInFlight(axes, cameraForward, cameraRight, groundMove);
            else MoveOnGround(groundMove);

            if (animationDriver != null)
            {
                float speed = flying ? currentFlightVelocity.magnitude / Mathf.Max(1f, boostedFlightSpeed) : groundMove.magnitude;
                animationDriver.SetLocomotion(speed, controller.isGrounded, verticalVelocity.y);
                animationDriver.SetFlight(flying && axes.sqrMagnitude < 0.05f,
                    flying && axes.sqrMagnitude >= 0.05f, flying && input.BoostHeld);
            }
            if (cape != null) cape.SetFlightState(flying, flying && input.BoostHeld);
        }

        private void MoveOnGround(Vector3 move)
        {
            if (move.sqrMagnitude > 0.001f)
                RotateTowards(move, rotationSpeed);

            bool grounded = controller.isGrounded;
            if (grounded && verticalVelocity.y < 0f) verticalVelocity.y = -2f;
            if (grounded && input.ConsumeJump())
                verticalVelocity.y = Mathf.Sqrt(jumpHeight * -2f * gravity);

            verticalVelocity.y += gravity * Time.deltaTime;
            controller.Move((move * moveSpeed + verticalVelocity) * Time.deltaTime);
        }

        private void MoveInFlight(Vector2 axes, Vector3 cameraForward, Vector3 cameraRight, Vector3 flatMove)
        {
            float verticalInput = 0f;
            if (input.ConsumeJump()) verticalInput = 1f;
            if (axes.y < -0.1f) verticalInput = -1f;

            Vector3 desiredDirection = cameraForward * axes.y + cameraRight * axes.x;
            desiredDirection += Vector3.up * verticalInput;
            desiredDirection = desiredDirection.sqrMagnitude > 0.001f ? desiredDirection.normalized : Vector3.zero;

            float targetSpeed = input.BoostHeld ? boostedFlightSpeed : flightSpeed;
            Vector3 desiredVelocity = desiredDirection * targetSpeed;
            currentFlightVelocity = Vector3.MoveTowards(currentFlightVelocity, desiredVelocity, flightAcceleration * targetSpeed * Time.deltaTime);

            if (desiredDirection.sqrMagnitude > 0.001f)
                RotateTowards(desiredDirection, flightTurnSpeed);

            controller.Move(currentFlightVelocity * Time.deltaTime);
            if (controller.isGrounded && currentFlightVelocity.y <= 0f)
                ToggleFlight();
        }

        private void ToggleFlight()
        {
            flying = !flying;
            if (flying)
            {
                verticalVelocity = Vector3.zero;
                currentFlightVelocity = Vector3.up * 1.5f;
            }
            else
            {
                currentFlightVelocity = Vector3.zero;
                verticalVelocity.y = -1f;
            }
        }

        private void RotateTowards(Vector3 direction, float speed)
        {
            if (direction.sqrMagnitude < 0.001f) return;
            Quaternion target = Quaternion.LookRotation(direction.normalized, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, target, speed * Time.deltaTime);
        }
    }
}