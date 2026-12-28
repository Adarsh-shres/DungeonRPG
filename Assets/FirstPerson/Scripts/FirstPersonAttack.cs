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
    [SerializeField] private GameObject swordVisual;
    [SerializeField] private GameObject daggerVisual;

    private enum Weapon { Sword, Dagger }
    private Weapon selectedWeapon = Weapon.Sword;
    private Weapon? queuedWeapon;

    [SerializeField, Min(1)] private int damage = 25;
    [SerializeField, Min(0.1f)] private float attackRange = 2f;
    [SerializeField, Range(0f, 0.99f), Tooltip("Fraction of attack range that deals full damage.")]
    private float fullDamageRangeFraction = 0.5f;
    [SerializeField, Range(0f, 1f), Tooltip("Fraction of base damage dealt at maximum reach. Hits deal at least 1 damage.")]
    private float maxRangeDamageMultiplier = 0.4f;
    [SerializeField, Range(0f, 1f)] private float impactTime = 0.35f;

    [Header("Weapon parry")]
    [SerializeField, Min(0f)] private float parryStaminaCost = 15f;
    [SerializeField, Range(0.06f, 0.38f)] private float parryWindow = 0.18f;
    [SerializeField, Range(0f, 90f)] private float parryFacingAngle = 65f;

    private const float ParryStartup = 0.06f;
    private const float ParryDuration = 0.48f;
    private float parryStarted = float.NegativeInfinity;
    private float parryContact = float.NegativeInfinity;
    private Transform parryPivot;
    private Vector3 restPosition;
    private Quaternion restRotation;
    private bool parryPoseApplied;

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
        if (armsAnimator && playerCamera && armsAnimator.transform.IsChildOf(playerCamera.transform))
        {
            parryPivot = armsAnimator.transform.parent == playerCamera.transform
                ? armsAnimator.transform : armsAnimator.transform.parent;
            restPosition = parryPivot.localPosition;
            restRotation = parryPivot.localRotation;
        }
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

        if (Cursor.lockState != CursorLockMode.Locked || !Application.isFocused)
        {
            queuedWeapon = null;
            return;
        }

        ReadInput(out bool toggle, out bool attack, out bool parry);
        HandleWeaponInput(state.shortNameHash, transitioning, ReadWeaponKey(), toggle, attack, parry);
    }

    private void HandleWeaponInput(int state, bool transitioning, Weapon? selection,
        bool toggleWeaponPressed, bool attackPressed, bool parryPressed)
    {
        // Complete a swing or parry before changing the visible weapon.
        queuedWeapon = selection ?? queuedWeapon;
        if (transitioning) return;
        float elapsed = Time.time - parryStarted;
        if (elapsed < ParryDuration) return;

        if (queuedWeapon.HasValue && (state == Relax || state == KnifeIdle))
        {
            selectedWeapon = queuedWeapon.Value;
            queuedWeapon = null;
            if (state == Relax) armsAnimator.SetTrigger(Equip);
            return;
        }

        if (parryPressed && state == KnifeIdle)
        {
            BeginParry();
            return;
        }

        if (toggleWeaponPressed && state == Relax)
            armsAnimator.SetTrigger(Equip);
        else if (toggleWeaponPressed && state == KnifeIdle)
            armsAnimator.SetTrigger(Unequip);
        else if (attackPressed && state == KnifeIdle)
        {
            impactPending = true;
            armsAnimator.SetTrigger(Attack);
        }
    }

    private void LateUpdate()
    {
        UpdateParryPose();
        if (equippedWeaponVisual == null || armsAnimator == null || !armsAnimator.isActiveAndEnabled) return;

        int state = armsAnimator.GetCurrentAnimatorStateInfo(0).shortNameHash;
        bool drawing = armsAnimator.IsInTransition(0) &&
            armsAnimator.GetNextAnimatorStateInfo(0).shortNameHash == KnifeDraw;
        bool visible = drawing || state == KnifeDraw || state == KnifeIdle || state == KnifeHit;
        bool showSword = swordVisual && (selectedWeapon == Weapon.Sword || !daggerVisual);
        if (swordVisual && swordVisual.activeSelf != showSword) swordVisual.SetActive(showSword);
        if (daggerVisual && daggerVisual.activeSelf == showSword) daggerVisual.SetActive(!showSword);
        if (equippedWeaponVisual.activeSelf != visible)
            equippedWeaponVisual.SetActive(visible);
    }

    private void OnDisable()
    {
        impactPending = false;
        queuedWeapon = null;
        CancelParry();
        if (equippedWeaponVisual != null) equippedWeaponVisual.SetActive(false);
    }

    private void OnApplicationFocus(bool focused)
    {
        if (!focused) CancelParry();
    }

    private void BeginParry()
    {
        if (stamina != null && !stamina.TrySpend(parryStaminaCost)) return;
        parryStarted = Time.time;
        parryContact = float.NegativeInfinity;
    }

    private void CancelParry()
    {
        parryStarted = parryContact = float.NegativeInfinity;
        RestoreParryPose();
    }

    public bool TryParry(Vector3 attackerPosition)
    {
        if (!isActiveAndEnabled || !armsAnimator || !armsAnimator.isActiveAndEnabled || !playerCamera)
            return false;

        float elapsed = Time.time - parryStarted;
        if (elapsed < ParryStartup || elapsed > ParryStartup + parryWindow
            || parryContact >= parryStarted
            || armsAnimator.GetCurrentAnimatorStateInfo(0).shortNameHash != KnifeIdle) return false;

        Vector3 forward = Vector3.ProjectOnPlane(playerCamera.transform.forward, Vector3.up);
        Vector3 towardAttacker = Vector3.ProjectOnPlane(attackerPosition - transform.position, Vector3.up);
        if (Vector3.Angle(forward, towardAttacker) > parryFacingAngle) return false;

        parryContact = Time.time;
        return true;
    }

    public void ShowParryClash(Vector3 contact)
    {
        // A sword can enter the capsule outside the camera frame. Keep the cue readable.
        Vector3 viewport = playerCamera.WorldToViewportPoint(contact);
        viewport.x = Mathf.Clamp(viewport.x, 0.32f, 0.68f);
        viewport.y = Mathf.Clamp(viewport.y, 0.43f, 0.64f);
        viewport.z = Mathf.Clamp(viewport.z, 0.78f, 1.4f);
        Vector3 point = playerCamera.ViewportToWorldPoint(viewport);
        Vector3 towardCamera = (playerCamera.transform.position - point).normalized;
        EnemyHitCue.Play(point, towardCamera, parry: true);
    }

    private void UpdateParryPose()
    {
        if (!parryPivot) return;

        float elapsed = Time.time - parryStarted;
        if (elapsed >= ParryDuration)
        {
            RestoreParryPose();
            return;
        }

        float lift = Mathf.SmoothStep(0f, 1f, elapsed / ParryStartup);
        float release = Mathf.SmoothStep(0f, 1f, (elapsed - 0.20f) / (ParryDuration - 0.20f));
        float pose = lift * (1f - release);
        float kickTime = Mathf.Clamp01((Time.time - parryContact) / 0.15f);
        float recoil = Mathf.Sin(kickTime * Mathf.PI) * (1f - kickTime);

        parryPivot.localPosition = restPosition + new Vector3(0.015f, 0.075f, -0.025f) * pose
            + Vector3.back * (0.09f * recoil);
        parryPivot.localRotation = restRotation * Quaternion.Euler(
            -4f * pose - 6f * recoil, -6f * pose, 10f * pose + 9f * recoil);
        parryPoseApplied = true;
    }

    private void RestoreParryPose()
    {
        if (!parryPoseApplied || !parryPivot) return;
        parryPivot.SetLocalPositionAndRotation(restPosition, restRotation);
        parryPoseApplied = false;
    }

    private void ApplyHit()
    {
        Ray aim = playerCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f));
        // Start the gameplay ray at the camera, rather than its near plane.
        aim.origin = playerCamera.transform.position;
        float closestDistance = attackRange;
        EnemyHealth victim = null;
        RaycastHit contact = default;
        foreach (RaycastHit hit in Physics.RaycastAll(aim, attackRange, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide))
        {
            Collider collider = hit.collider;
            if (hit.distance > closestDistance || collider.transform.IsChildOf(transform)) continue;
            EnemyHealth health = collider.GetComponentInParent<EnemyHealth>();
            if (collider.isTrigger && health == null) continue;
            closestDistance = hit.distance;
            victim = health;
            contact = hit;
        }
        if (victim == null) return;

        float fullDamageRange = attackRange * fullDamageRangeFraction;
        float falloff = Mathf.InverseLerp(fullDamageRange, attackRange, closestDistance);
        float scaledDamage = damage * Mathf.Lerp(1f, maxRangeDamageMultiplier, falloff);
        victim.TakeDamageAt(Mathf.Max(1, Mathf.RoundToInt(scaledDamage)), contact.point, contact.normal);
    }

    private static Weapon? ReadWeaponKey()
    {
#if ENABLE_INPUT_SYSTEM
        var keys = Keyboard.current;
        if (keys == null) return null;
        if (keys.digit1Key.wasPressedThisFrame || keys.numpad1Key.wasPressedThisFrame) return Weapon.Sword;
        if (keys.digit2Key.wasPressedThisFrame || keys.numpad2Key.wasPressedThisFrame) return Weapon.Dagger;
#elif ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1)) return Weapon.Sword;
        if (Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.Keypad2)) return Weapon.Dagger;
#endif
        return null;
    }

    private static void ReadInput(out bool toggleWeaponPressed, out bool attackPressed, out bool parryPressed)
    {
#if ENABLE_INPUT_SYSTEM
        toggleWeaponPressed = Keyboard.current?.rKey.wasPressedThisFrame ?? false;
        attackPressed = Mouse.current?.leftButton.wasPressedThisFrame ?? false;
        parryPressed = Mouse.current?.rightButton.wasPressedThisFrame ?? false;
#elif ENABLE_LEGACY_INPUT_MANAGER
        toggleWeaponPressed = Input.GetKeyDown(KeyCode.R);
        attackPressed = Input.GetMouseButtonDown(0);
        parryPressed = Input.GetMouseButtonDown(1);
#else
        toggleWeaponPressed = attackPressed = parryPressed = false;
#endif
    }
}
