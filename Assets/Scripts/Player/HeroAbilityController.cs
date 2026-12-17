using UnityEngine;
using UnityEngine.InputSystem;
using OverPeakRecreation.Character;
using OverPeakRecreation.Combat;

namespace OverPeak.Player
{
    /// <summary>Prototype punch, laser and telekinesis abilities. Public methods can be bound to touch UI.</summary>
    public sealed class HeroAbilityController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private Camera aimCamera;
        [SerializeField] private Transform abilityOrigin;
        [SerializeField] private CharacterAnimationDriver animationDriver;
        [SerializeField] private LineRenderer laserLine;

        [Header("Charge strike")]
        [SerializeField] private float punchRange = 3f;
        [SerializeField] private float punchDamage = 35f;
        [SerializeField] private float punchCooldown = 0.8f;

        [Header("Laser")]
        [SerializeField] private float laserRange = 45f;
        [SerializeField] private float laserDamagePerSecond = 22f;
        [SerializeField] private float laserEnergySeconds = 3f;
        [SerializeField] private float laserRechargePerSecond = 0.8f;
        [SerializeField] private LayerMask laserMask = Physics.DefaultRaycastLayers;

        [Header("Telekinesis")]
        [SerializeField] private float telekinesisRange = 18f;
        [SerializeField] private float holdDistance = 7f;
        [SerializeField] private float holdSpring = 18f;
        [SerializeField] private float throwImpulse = 18f;
        [SerializeField] private float maxHeldMass = 80f;
        [SerializeField] private LayerMask telekinesisMask = Physics.DefaultRaycastLayers;

        private float nextPunchTime;
        private float laserEnergy;
        private Rigidbody heldBody;
        private bool laserActive;
        private InputAction punchAction, laserAction, telekinesisAction, throwAction;

        private void Awake()
        {
            if (aimCamera == null) aimCamera = Camera.main;
            if (abilityOrigin == null && aimCamera != null) abilityOrigin = aimCamera.transform;
            if (animationDriver == null) animationDriver = GetComponentInChildren<CharacterAnimationDriver>(true);
            laserEnergy = laserEnergySeconds;
            if (laserLine != null) laserLine.enabled = false;

            punchAction = new InputAction("Punch", InputActionType.Button);
            punchAction.AddBinding("<Keyboard>/1");
            punchAction.AddBinding("<Mouse>/leftButton");
            laserAction = new InputAction("Laser", InputActionType.Button, "<Keyboard>/2");
            telekinesisAction = new InputAction("Telekinesis", InputActionType.Button, "<Keyboard>/3");
            throwAction = new InputAction("Throw", InputActionType.Button, "<Keyboard>/4");
            punchAction.performed += _ => ChargePunch();
            laserAction.performed += _ => ToggleLaser();
            telekinesisAction.performed += _ => ToggleTelekinesis();
            throwAction.performed += _ => ThrowTelekinesisObject();
        }

        private void OnEnable()
        {
            punchAction?.Enable();
            laserAction?.Enable();
            telekinesisAction?.Enable();
            throwAction?.Enable();
        }

        private void Update()
        {
            if (laserActive) TickLaser();
            else laserEnergy = Mathf.Min(laserEnergySeconds, laserEnergy + laserRechargePerSecond * Time.deltaTime);
            if (heldBody != null) MoveHeldBody();
        }

        public void ChargePunch()
        {
            if (Time.time < nextPunchTime || aimCamera == null) return;
            nextPunchTime = Time.time + punchCooldown;
            if (animationDriver != null) animationDriver.TriggerAttack(1);
            Ray ray = new Ray(aimCamera.transform.position, aimCamera.transform.forward);
            if (!Physics.SphereCast(ray, 0.45f, out RaycastHit hit, punchRange, laserMask, QueryTriggerInteraction.Ignore)) return;
            IDamageable target = hit.collider.GetComponentInParent<IDamageable>();
            if (target != null) target.TakeDamage(punchDamage, hit.point, ray.direction);
            Rigidbody body = hit.collider.attachedRigidbody;
            if (body != null && !body.isKinematic) body.AddForceAtPosition(ray.direction * 7f, hit.point, ForceMode.Impulse);
        }

        public void ToggleLaser()
        {
            laserActive = !laserActive && laserEnergy > 0.05f;
            if (laserLine != null) laserLine.enabled = laserActive;
            if (animationDriver != null && laserActive) animationDriver.TriggerAttack(2);
        }

        private void TickLaser()
        {
            if (aimCamera == null || laserEnergy <= 0f)
            {
                laserActive = false;
                if (laserLine != null) laserLine.enabled = false;
                return;
            }
            float dt = Time.deltaTime;
            laserEnergy = Mathf.Max(0f, laserEnergy - dt);
            Ray ray = new Ray(aimCamera.transform.position, aimCamera.transform.forward);
            Vector3 end = ray.origin + ray.direction * laserRange;
            if (Physics.Raycast(ray, out RaycastHit hit, laserRange, laserMask, QueryTriggerInteraction.Ignore))
            {
                end = hit.point;
                IDamageable target = hit.collider.GetComponentInParent<IDamageable>();
                if (target != null) target.TakeDamage(laserDamagePerSecond * dt, hit.point, ray.direction);
            }
            if (laserLine != null)
            {
                laserLine.SetPosition(0, abilityOrigin != null ? abilityOrigin.position : ray.origin);
                laserLine.SetPosition(1, end);
            }
        }

        public void ToggleTelekinesis()
        {
            if (heldBody != null)
            {
                heldBody.useGravity = true;
                heldBody = null;
                return;
            }
            if (aimCamera == null) return;
            Ray ray = new Ray(aimCamera.transform.position, aimCamera.transform.forward);
            if (!Physics.SphereCast(ray, 0.35f, out RaycastHit hit, telekinesisRange, telekinesisMask, QueryTriggerInteraction.Ignore)) return;
            Rigidbody body = hit.rigidbody;
            if (body == null || body.isKinematic || body.mass > maxHeldMass) return;
            heldBody = body;
            heldBody.useGravity = false;
            heldBody.velocity = Vector3.zero;
            if (animationDriver != null) animationDriver.TriggerAttack(3);
        }

        public void ThrowTelekinesisObject()
        {
            if (heldBody == null || aimCamera == null) return;
            heldBody.useGravity = true;
            heldBody.AddForce(aimCamera.transform.forward * throwImpulse, ForceMode.VelocityChange);
            heldBody = null;
        }

        private void MoveHeldBody()
        {
            if (aimCamera == null) return;
            Vector3 target = aimCamera.transform.position + aimCamera.transform.forward * holdDistance;
            Vector3 acceleration = (target - heldBody.worldCenterOfMass) * holdSpring - heldBody.velocity * 4f;
            heldBody.AddForce(acceleration, ForceMode.Acceleration);
        }

        private void OnDisable()
        {
            punchAction?.Disable();
            laserAction?.Disable();
            telekinesisAction?.Disable();
            throwAction?.Disable();
            laserActive = false;
            if (laserLine != null) laserLine.enabled = false;
            if (heldBody != null) { heldBody.useGravity = true; heldBody = null; }
        }

        private void OnDestroy()
        {
            punchAction?.Dispose();
            laserAction?.Dispose();
            telekinesisAction?.Dispose();
            throwAction?.Dispose();
        }
    }
}