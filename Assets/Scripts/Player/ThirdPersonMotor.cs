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

        [Header("Movement")]
        [SerializeField, Min(0f)] private float moveSpeed = 5f;
        [SerializeField, Min(0f)] private float rotationSpeed = 12f;
        [SerializeField, Min(0f)] private float jumpHeight = 1.35f;
        [SerializeField] private float gravity = -24f;

        private CharacterController controller;
        private Vector3 verticalVelocity;

        private void Awake()
        {
            controller = GetComponent<CharacterController>();
            if (input == null) input = GetComponent<PlayerInputReader>();
            if (cameraTransform == null && Camera.main != null)
                cameraTransform = Camera.main.transform;
            if (animationDriver == null)
                animationDriver = GetComponentInChildren<CharacterAnimationDriver>(true);
        }

        private void Update()
        {
            if (input == null || cameraTransform == null) return;

            Vector2 axes = Vector2.ClampMagnitude(input.Move, 1f);
            Vector3 forward = Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up).normalized;
            Vector3 right = Vector3.ProjectOnPlane(cameraTransform.right, Vector3.up).normalized;
            Vector3 move = Vector3.ClampMagnitude(forward * axes.y + right * axes.x, 1f);

            if (move.sqrMagnitude > 0.001f)
            {
                Quaternion target = Quaternion.LookRotation(move, Vector3.up);
                transform.rotation = Quaternion.Slerp(
                    transform.rotation, target, rotationSpeed * Time.deltaTime);
            }

            bool groundedBeforeMove = controller.isGrounded;
            bool jumpPressed = input.ConsumeJump();
            if (groundedBeforeMove && verticalVelocity.y < 0f)
                verticalVelocity.y = -2f;
            if (groundedBeforeMove && jumpPressed)
                verticalVelocity.y = Mathf.Sqrt(jumpHeight * -2f * gravity);

            verticalVelocity.y += gravity * Time.deltaTime;
            controller.Move((move * moveSpeed + verticalVelocity) * Time.deltaTime);

            if (animationDriver == null)
                animationDriver = GetComponentInChildren<CharacterAnimationDriver>(true);

            if (animationDriver != null)
            {
                float normalizedSpeed = moveSpeed > 0f ? move.magnitude : 0f;
                animationDriver.SetLocomotion(
                    normalizedSpeed,
                    controller.isGrounded,
                    verticalVelocity.y);
            }
        }
    }
}
