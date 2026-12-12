using UnityEngine;
using OverPeak.Input;

namespace OverPeak.Player
{
    [RequireComponent(typeof(CharacterController))]
    public sealed class ThirdPersonMotor : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private PlayerInputReader input;
        [SerializeField] private Transform cameraTransform;

        [Header("Movement")]
        [SerializeField, Min(0f)] private float moveSpeed = 5f;
        [SerializeField, Min(0f)] private float rotationSpeed = 12f;
        [SerializeField, Min(0f)] private float jumpHeight = 1.35f;
        [SerializeField] private float gravity = -24f;

        private CharacterController _controller;
        private Vector3 _verticalVelocity;

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            if (input == null) input = GetComponent<PlayerInputReader>();
            if (cameraTransform == null && Camera.main != null)
                cameraTransform = Camera.main.transform;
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

            if (_controller.isGrounded && _verticalVelocity.y < 0f)
                _verticalVelocity.y = -2f;

            if (_controller.isGrounded && input.ConsumeJump())
                _verticalVelocity.y = Mathf.Sqrt(jumpHeight * -2f * gravity);

            _verticalVelocity.y += gravity * Time.deltaTime;
            Vector3 velocity = move * moveSpeed + _verticalVelocity;
            _controller.Move(velocity * Time.deltaTime);
        }
    }
}
