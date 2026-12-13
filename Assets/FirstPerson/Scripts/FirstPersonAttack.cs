using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

[DisallowMultipleComponent]
public sealed class FirstPersonAttack : MonoBehaviour
{
    [SerializeField] private Animator armsAnimator;
    [SerializeField] private Camera playerCamera;
    [SerializeField] private GameObject equippedWeaponVisual;
    [SerializeField, Min(0f)] private float daggerStaminaCost = 10f;
    [SerializeField, Min(1)] private int damage = 25;
    [SerializeField, Min(0.1f)] private float attackRange = 2f;
    [SerializeField, Range(0f, 0.99f), Tooltip("Fraction of attack range that deals full damage.")]
    private float fullDamageRangeFraction = 0.5f;
    [SerializeField, Range(0f, 1f), Tooltip("Fraction of base damage dealt at maximum reach. Hits deal at least 1 damage.")]
    private float maxRangeDamageMultiplier = 0.4f;
    [SerializeField, Range(0f, 1f)] private float impactTime = 0.35f;

    private static readonly int Relax = Animator.StringToHash("ArmsRig|relax");
    private static readonly int KnifeDraw = Animator.StringToHash("ArmsRig|knife_draw");
    private static readonly int KnifeIdle = Animator.StringToHash("ArmsRig|knife_idle");
    private static readonly int KnifeHit = Animator.StringToHash("ArmsRig|knife_hit_01");
    private static readonly int Equip = Animator.StringToHash("Equip");
    private static readonly int Unequip = Animator.StringToHash("Unequip");
    private static readonly int Attack = Animator.StringToHash("Attack");
    private bool impactPending;
    private PlayerStamina stamina;

    private void Awake()
    {
        stamina = GetComponent<PlayerStamina>();
    }

    private void Update()
    {
        if (armsAnimator == null || !armsAnimator.isActiveAndEnabled || playerCamera == null) return;

        bool transitioning = armsAnimator.IsInTransition(0);
        AnimatorStateInfo state = armsAnimator.GetCurrentAnimatorStateInfo(0);
        AnimatorStateInfo strike = transitioning ? armsAnimator.GetNextAnimatorStateInfo(0) : state;
        if (strike.shortNameHash != KnifeHit) strike = state;
        if (impactPending && strike.shortNameHash == KnifeHit && strike.normalizedTime >= impactTime)
        {
            impactPending = false;
            ApplyHit();
        }

        if (transitioning || Cursor.lockState != CursorLockMode.Locked || !Application.isFocused) return;
        ReadInput(out bool toggleWeaponPressed, out bool attackPressed);
        if (toggleWeaponPressed && state.shortNameHash == Relax)
            armsAnimator.SetTrigger(Equip);
        else if (toggleWeaponPressed && state.shortNameHash == KnifeIdle)
            armsAnimator.SetTrigger(Unequip);
        else if (attackPressed && state.shortNameHash == KnifeIdle)
        {
            if (stamina != null && !stamina.TrySpend(daggerStaminaCost)) return;

            impactPending = true;
            armsAnimator.SetTrigger(Attack);
        }
    }

    private void LateUpdate()
    {
        if (equippedWeaponVisual == null || armsAnimator == null || !armsAnimator.isActiveAndEnabled) return;

        int state = armsAnimator.GetCurrentAnimatorStateInfo(0).shortNameHash;
        bool drawing = armsAnimator.IsInTransition(0) &&
            armsAnimator.GetNextAnimatorStateInfo(0).shortNameHash == KnifeDraw;
        bool visible = drawing || state == KnifeDraw || state == KnifeIdle || state == KnifeHit;
        if (equippedWeaponVisual.activeSelf != visible)
            equippedWeaponVisual.SetActive(visible);
    }

    private void OnDisable()
    {
        impactPending = false;
        if (equippedWeaponVisual != null) equippedWeaponVisual.SetActive(false);
    }

    private void ApplyHit()
    {
        Ray aim = playerCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f));
        // Start the gameplay ray at the camera, rather than its near plane.
        aim.origin = playerCamera.transform.position;
        float closestDistance = attackRange;
        EnemyHealth victim = null;
        foreach (RaycastHit hit in Physics.RaycastAll(aim, attackRange, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide))
        {
            Collider collider = hit.collider;
            if (hit.distance > closestDistance || collider.transform.IsChildOf(transform)) continue;
            EnemyHealth health = collider.GetComponentInParent<EnemyHealth>();
            if (collider.isTrigger && health == null) continue;
            closestDistance = hit.distance;
            victim = health;
        }
        if (victim == null) return;

        float fullDamageRange = attackRange * fullDamageRangeFraction;
        float falloff = Mathf.InverseLerp(fullDamageRange, attackRange, closestDistance);
        float scaledDamage = damage * Mathf.Lerp(1f, maxRangeDamageMultiplier, falloff);
        victim.TakeDamage(Mathf.Max(1, Mathf.RoundToInt(scaledDamage)));
    }

    private static void ReadInput(out bool toggleWeaponPressed, out bool attackPressed)
    {
#if ENABLE_INPUT_SYSTEM
        toggleWeaponPressed = Keyboard.current?.rKey.wasPressedThisFrame ?? false;
        attackPressed = Mouse.current?.leftButton.wasPressedThisFrame ?? false;
#elif ENABLE_LEGACY_INPUT_MANAGER
        toggleWeaponPressed = Input.GetKeyDown(KeyCode.R);
        attackPressed = Input.GetMouseButtonDown(0);
#else
        toggleWeaponPressed = attackPressed = false;
#endif
    }
}
