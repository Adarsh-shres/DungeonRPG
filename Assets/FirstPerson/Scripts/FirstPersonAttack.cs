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
    [SerializeField, Min(1)] private int damage = 25;
    [SerializeField, Min(0.1f)] private float attackRange = 2f;
    [SerializeField, Range(0f, 0.99f), Tooltip("Fraction of attack range that deals full damage.")]
    private float fullDamageRangeFraction = 0.5f;
    [SerializeField, Range(0f, 1f), Tooltip("Fraction of base damage dealt at maximum reach. Hits deal at least 1 damage.")]
    private float maxRangeDamageMultiplier = 0.4f;
    [SerializeField, Range(0f, 1f)] private float impactTime = 0.35f;

    private enum Weapon { Sword, Dagger }

    [Header("Weapon parry")]
    [SerializeField] private Weapon selectedWeapon = Weapon.Dagger;
    [SerializeField] private Transform weaponBlade;
    [SerializeField, Min(0f)] private float parryStaminaCost = 15f;
    [SerializeField, Range(0.06f, 0.38f)] private float parryWindow = 0.18f;
    [SerializeField, Range(0f, 90f)] private float parryFacingAngle = 65f;

    public enum ParryResult { Miss, Block, Deflect, SwordRecoil, DaggerBind }
    [SerializeField, Range(.02f, .18f)] private float perfectWindow = .10f;
    [SerializeField, Min(1f)] private float blockCost = 24f;
    [SerializeField, Min(.1f)] private float guardBreakDuration = .72f;
    public const float BindDuration = .70f;
    private const float BindRelease = .20f;
    private ParryResult response;
    private float nextSpark;
    private bool Binding => response == ParryResult.DaggerBind && Time.time < parryContact + BindDuration + BindRelease;
    private const float ParryStartup = .055f;
    private const float LowerTime = .13f;
    private float loweredAt = float.NegativeInfinity, nextParry, brokenUntil;
    private bool guarding, canParry, readingInput, wasHeld;
    public bool Guarding => guarding || Binding;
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
        if (!weaponBlade && equippedWeaponVisual)
        {
            var mesh = equippedWeaponVisual.GetComponentInChildren<MeshFilter>(true);
            if (mesh) weaponBlade = mesh.transform;
        }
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
            if (readingInput) CancelParry();
            readingInput = false;
            return;
        }

        readingInput = true;
#if ENABLE_INPUT_SYSTEM
        Vector2 delta = Mouse.current?.delta.ReadValue() ?? Vector2.zero;
#else
        Vector2 delta = new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")) * 20f;
#endif
        TrackGuardGesture(delta, Time.unscaledDeltaTime);
        ReadInput(out bool toggle, out bool attack, out bool parry, out bool held);
        HandleWeaponInput(state.shortNameHash, transitioning, toggle, attack, parry, held);
    }

    private void HandleWeaponInput(int state, bool transitioning,
        bool toggleWeaponPressed, bool attackPressed, bool parryPressed, bool held)
    {
        if (transitioning) return;
        if (Time.time < brokenUntil || Binding) return;
        if (state == KnifeIdle && (held || parryPressed))
        {
            if (!guarding) RaiseGuard(parryPressed);
            return;
        }
        if (guarding)
        {
            // A tap still gets one short attempt. Holding never refreshes that attempt.
            if (canParry && Time.time < parryStarted + ParryStartup + parryWindow) return;
            LowerGuard();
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
        if (equippedWeaponVisual.activeSelf != visible)
            equippedWeaponVisual.SetActive(visible);
    }

    private void OnDisable()
    {
        impactPending = false;
        CancelParry();
        if (equippedWeaponVisual != null) equippedWeaponVisual.SetActive(false);
    }

    private void OnApplicationFocus(bool focused)
    {
        if (!focused) CancelParry();
    }

    public enum GuardSide { Left = -1, High = 0, Right = 1, Unblockable = 2 }
    private GuardSide guardSide;

    [SerializeField] private bool mouseParry = true;
    [SerializeField, Range(6f, 60f)] private float flickThreshold = 18f;
    private Vector2 recentMotion;
    private bool awaitingFlick;

    // Locked cursors stay centred. Use brief relative motion either side of the press.
    private void TrackGuardGesture(Vector2 delta, float dt)
    {
        if (!mouseParry) { recentMotion = Vector2.zero; return; }
        if (guarding && (!awaitingFlick || !canParry || Time.time - parryStarted > .11f))
        {
            recentMotion = Vector2.zero;
            return;
        }
        recentMotion = Vector2.ClampMagnitude(recentMotion * Mathf.Exp(-dt / .065f) + delta, flickThreshold * 2f);
        if (guarding) TryFlick();
    }

    private void TryFlick()
    {
        if (Mathf.Abs(recentMotion.x) < flickThreshold ||
            Mathf.Abs(recentMotion.x) < Mathf.Abs(recentMotion.y) * 1.35f) return;
        guardSide = recentMotion.x < 0 ? GuardSide.Left : GuardSide.Right;
        awaitingFlick = false;
    }

    // Explicit keyboard directions take priority over camera movement.
    private static GuardSide ReadGuardSide()
    {
#if ENABLE_INPUT_SYSTEM
        var keys = Keyboard.current;
        bool left = keys?.aKey.isPressed ?? false;
        bool right = keys?.dKey.isPressed ?? false;
#else
        bool left = Input.GetKey(KeyCode.A);
        bool right = Input.GetKey(KeyCode.D);
#endif
        return left == right ? GuardSide.High : left ? GuardSide.Left : GuardSide.Right;
    }

    private void RaiseGuard(bool freshPress)
    {
        guardSide = ReadGuardSide();
        awaitingFlick = mouseParry && guardSide == GuardSide.High && freshPress;
        if (awaitingFlick) TryFlick();
        guarding = true;
        canParry = freshPress && Time.time >= nextParry;
        if (canParry) nextParry = Time.time + .4f;
        response = ParryResult.Miss;
        parryStarted = Time.time;
        parryContact = float.NegativeInfinity;
    }

    private void LowerGuard()
    {
        canParry = guarding = false;
        loweredAt = Time.time;
    }

    private void CancelParry()
    {
        recentMotion = Vector2.zero;
        response = ParryResult.Miss;
        guarding = canParry = false;
        parryStarted = parryContact = loweredAt = float.NegativeInfinity;
        RestoreParryPose();
    }

    public ParryResult ResolveParry(Vector3 attackerPosition, bool heavy, GuardSide incoming = GuardSide.High)
    {
        if (incoming == GuardSide.Unblockable) return ParryResult.Miss;
        if (!isActiveAndEnabled || !armsAnimator || !armsAnimator.isActiveAndEnabled || !playerCamera)
            return ParryResult.Miss;

        float elapsed = Time.time - parryStarted;
        if (!guarding || Binding || elapsed < ParryStartup || armsAnimator.IsInTransition(0)
            || armsAnimator.GetCurrentAnimatorStateInfo(0).shortNameHash != KnifeIdle) return ParryResult.Miss;

        Vector3 forward = Vector3.ProjectOnPlane(playerCamera.transform.forward, Vector3.up);
        Vector3 towardAttacker = Vector3.ProjectOnPlane(attackerPosition - transform.position, Vector3.up);
        if (Vector3.Angle(forward, towardAttacker) > parryFacingAngle) return ParryResult.Miss;

        // A frontal guard catches any cut. Only matching directions earn a counter.
        bool timed = incoming == guardSide && canParry && elapsed <= ParryStartup + parryWindow;
        canParry = false;
        parryContact = Time.time;
        float cost = timed ? parryStaminaCost : blockCost * (heavy ? 1.5f : 1f);
        if (stamina && !stamina.TrySpend(cost))
        {
            stamina.TrySpend(stamina.Current);
            LowerGuard();
            brokenUntil = Time.time + guardBreakDuration;
            return response = ParryResult.Miss;
        }
        if (!timed) return response = ParryResult.Block;

        bool perfect = Mathf.Abs(elapsed - ParryStartup - parryWindow * .5f) <= perfectWindow * .5f;
        if (selectedWeapon == Weapon.Dagger && weaponBlade && parryPivot)
        {
            response = ParryResult.DaggerBind;
            nextSpark = Time.time;
        }
        else response = perfect ? ParryResult.SwordRecoil : ParryResult.Deflect;
        return response;
    }

    // The dagger mesh runs along its local +Z. Drag the contact from guard to tip.
    public bool BindBlades(Transform sword, Vector3 tip, float progress)
    {
        if (!Binding || !isActiveAndEnabled || !weaponBlade || !parryPivot || !playerCamera) return false;
        Transform wrist = sword.parent;
        Vector3 edge = weaponBlade.TransformPoint(Vector3.forward * Mathf.SmoothStep(.095f, .24f, progress));
        Vector3 toward = edge - wrist.position;
        Vector3 blade = sword.TransformPoint(tip) - wrist.position;
        if (toward.magnitude > blade.magnitude + .32f || toward.sqrMagnitude < .04f) return false;

        float weight = Mathf.SmoothStep(0, 1, progress / .09f);
        Quaternion align = Quaternion.FromToRotation(blade, toward);
        wrist.rotation = Quaternion.Slerp(Quaternion.identity, align, weight) * wrist.rotation;
        Vector3 point = wrist.position + toward.normalized * Mathf.Min(toward.magnitude, blade.magnitude - .025f);
        parryPivot.position += Vector3.ClampMagnitude(point - edge, .025f) * weight;
        if (weight > .7f && Time.time >= nextSpark)
        {
            EnemyHitCue.Play(point, (playerCamera.transform.position - point).normalized, parry: true, scrape: true);
            nextSpark = Time.time + .088f;
        }
        return true;
    }

    // Wayfarer points along local -Z, the dagger along +Z. Seat the incoming edge
    // against the weapon only after physical contact has been confirmed.
    public void MeetGuard(Transform sword, Vector3 tip, bool spark)
    {
        Transform wrist = sword.parent;
        Vector3 localEdge = selectedWeapon == Weapon.Sword ? Vector3.back * .27f : Vector3.forward * .15f;
        Vector3 point = weaponBlade ? weaponBlade.TransformPoint(localEdge)
            : playerCamera.ViewportToWorldPoint(new Vector3(.5f, .48f, .65f));
        Vector3 edge = sword.TransformPoint(tip) - wrist.position;
        Vector3 goal = point + playerCamera.transform.forward * .026f - wrist.position;
        if (goal.sqrMagnitude > .025f)
        {
            Quaternion turn = Quaternion.FromToRotation(edge, goal);
            wrist.rotation = Quaternion.RotateTowards(Quaternion.identity, turn, 70f) * wrist.rotation;
        }
        if (spark) EnemyHitCue.Play(point, (playerCamera.transform.position - point).normalized, parry: true);
    }

    private void UpdateParryPose()
    {
        if (!parryPivot) return;

        float elapsed = Time.time - parryStarted;
        if (!guarding && !Binding && Time.time >= loweredAt + LowerTime)
        {
            RestoreParryPose();
            return;
        }

        float lift = Mathf.SmoothStep(0f, 1f, elapsed / ParryStartup);
        float release = guarding ? 0 : Mathf.SmoothStep(0, 1, (Time.time - loweredAt) / LowerTime);
        float pose = lift * (1f - release);
        float kickTime = Mathf.Clamp01((Time.time - parryContact) / 0.15f);
        float recoil = Mathf.Sin(kickTime * Mathf.PI) * (1f - kickTime);

        bool sword = selectedWeapon == Weapon.Sword;
        Vector3 guard = sword ? new Vector3(-.03f, -.088f, -.025f) : new Vector3(-.075f, .02f, -.04f);
        parryPivot.localPosition = restPosition + (guard + (guardSide == GuardSide.High ? Vector3.up * .045f : Vector3.right * (.085f * (int)guardSide))) * pose
            + Vector3.back * (0.09f * recoil);
        parryPivot.localRotation = restRotation * Quaternion.Euler(
            -1f * pose - 8f * recoil, -3f * pose, ((sword ? 19f : -8f) - 21f * (int)guardSide) * pose + 9f * recoil);
        if (Binding)
        {
            float age = Time.time - parryContact;
            float drag = Mathf.SmoothStep(0, 1, age / BindDuration);
            float hold = Mathf.SmoothStep(0, 1, age / .065f)
                * (1 - Mathf.SmoothStep(0, 1, (age - BindDuration) / BindRelease));
            Vector3 slide = new Vector3(.012f - .03f * drag, .045f - .045f * drag, -.06f);
            slide.y += .003f * Mathf.Sin(age * 155f);
            parryPivot.localPosition = Vector3.Lerp(parryPivot.localPosition, restPosition + slide, hold);
            parryPivot.localRotation = Quaternion.Slerp(parryPivot.localRotation,
                restRotation * Quaternion.Euler(-5, 2, -4 + 5 * drag), hold);
        }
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

    private void ReadInput(out bool toggleWeaponPressed, out bool attackPressed, out bool parryPressed, out bool held)
    {
#if ENABLE_INPUT_SYSTEM
        toggleWeaponPressed = Keyboard.current?.rKey.wasPressedThisFrame ?? false;
        attackPressed = Mouse.current?.leftButton.wasPressedThisFrame ?? false;
        held = Mouse.current?.rightButton.isPressed ?? false;
        parryPressed = Mouse.current?.rightButton.wasPressedThisFrame ?? false;
#elif ENABLE_LEGACY_INPUT_MANAGER
        toggleWeaponPressed = Input.GetKeyDown(KeyCode.R);
        attackPressed = Input.GetMouseButtonDown(0);
        held = Input.GetMouseButton(1);
        parryPressed = Input.GetMouseButtonDown(1);
#else
        toggleWeaponPressed = attackPressed = parryPressed = held = false;
#endif
        // A held-state edge also catches devices which did not report a press event.
        parryPressed |= held && !wasHeld;
        wasHeld = held;
    }
}
