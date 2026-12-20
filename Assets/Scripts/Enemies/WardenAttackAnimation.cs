using UnityEngine;

[DisallowMultipleComponent, RequireComponent(typeof(EnemyChase))]
public sealed class WardenAttackAnimation : MonoBehaviour
{
    [SerializeField] private Transform model;
    [SerializeField] private AnimationClip chop;
    [SerializeField, Min(0f)] private float reach = 1.9f;
    [SerializeField, Min(0f)] private float recovery = 1.2f;

    [Header("Sword contact")]
    [SerializeField] private Transform sword;
    [SerializeField] private Vector3 bladeBase;
    [SerializeField] private Vector3 bladeTip;
    [SerializeField, Min(0.01f)] private float bladeRadius = 0.115f;
    [SerializeField, Min(1)] private int damage = 20;
    [SerializeField, Range(0, 1)] private float damageStart = 0.54f;
    [SerializeField, Range(0, 1)] private float damageEnd = 0.74f;

    private readonly Collider[] contacts = new Collider[16];
    private Transform head;
    private Quaternion headRestLocal, headRestFacing;
    private Transform gazeTarget, gazeCamera;
    private Quaternion committedFacing;
    private float lastSample;
    private bool hitThisSwing;
    private EnemyChase chase;
    private EnemyPoise poise;
    private bool swinging;
    private float started, ready;

    private void Awake()
    {
        chase = GetComponent<EnemyChase>();
        poise = GetComponent<EnemyPoise>();
        if (model) head = model.Find("Crypt Warden/Hips/Spine/Head");
        if (head)
        {
            headRestLocal = head.localRotation;
            headRestFacing = Quaternion.Inverse(transform.rotation) * head.rotation;
        }
    }

    private void LateUpdate()
    {
        if (!model || !chop) return;
        if ((poise && poise.Broken) || !chase.isActiveAndEnabled || !chase.Target)
        {
            ResetSwing();
            return;
        }

        if (!swinging)
        {

            Vector3 delta = chase.Target.position - transform.position;
            if (delta.sqrMagnitude > reach * reach) return;
            Vector3 flat = Vector3.ProjectOnPlane(delta, Vector3.up);
            if (flat.sqrMagnitude < 0.001f) return;

            Quaternion aim = Quaternion.LookRotation(flat);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, aim, 360f * Time.deltaTime);
            if (Time.time < ready || Quaternion.Angle(transform.rotation, aim) > 2f) return;

            Vector3 origin = transform.position + Vector3.up;
            if (Physics.Raycast(origin, delta.normalized, out RaycastHit hit, delta.magnitude,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                && !hit.transform.IsChildOf(chase.Target)) return;

            swinging = true;
            committedFacing = aim;
            chase.SetAttacking(true);
            lastSample = 0f;
            hitThisSwing = false;
            started = Time.time;
            ready = started + chop.length + recovery;
        }

        // The clip only drives the upper body. Navigation and poise own the roots.
        transform.rotation = committedFacing;
        float elapsed = Time.time - started;
        // Sample intermediate poses so a low frame rate cannot skip the downswing.
        float from = Mathf.Max(lastSample, damageStart * chop.length);
        float to = Mathf.Min(elapsed, damageEnd * chop.length);
        if (sword && !hitThisSwing && to > from)
        {
            int steps = Mathf.CeilToInt((to - from) * 90f);
            for (int i = 1; i <= steps && !hitThisSwing; i++)
            {
                chop.SampleAnimation(model.gameObject, Mathf.Lerp(from, to, (float)i / steps));
                CheckBlade();
            }
        }
        lastSample = elapsed;
        if (elapsed >= chop.length) ResetSwing();
        else
        {
            chop.SampleAnimation(model.gameObject, elapsed);
            AimHead();
        }
    }

    private void AimHead()
    {
        if (!head) return;
        if (gazeTarget != chase.Target)
        {
            gazeTarget = chase.Target;
            gazeCamera = gazeTarget.GetComponentInChildren<Camera>()?.transform;
        }

        Vector3 eyes = gazeCamera ? gazeCamera.position : gazeTarget.position + Vector3.up * 1.6f;
        Vector3 direction = eyes - head.position;
        if (direction.sqrMagnitude < 0.001f) return;
        Quaternion look = Quaternion.LookRotation(direction, Vector3.up);
        // Allow the skull to follow a small sidestep while the sword keeps its committed arc.
        head.rotation = Quaternion.RotateTowards(committedFacing, look, 30f) * headRestFacing;
    }

    private void CheckBlade()
    {
        Vector3 start = sword.TransformPoint(bladeBase);
        Vector3 end = sword.TransformPoint(bladeTip);
        int count = Physics.OverlapCapsuleNonAlloc(start, end, bladeRadius, contacts,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            if (!contacts[i].transform.IsChildOf(chase.Target)) continue;
            if (!chase.Target.TryGetComponent(out PlayerHealth health)) continue;

            Vector3 chest = transform.position + Vector3.up;
            if (Physics.Linecast(chest, chase.Target.position + Vector3.up, out RaycastHit block,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                && !block.transform.IsChildOf(chase.Target)) return;

            hitThisSwing = true;
            health.TakeDamage(damage);
            return;
        }
    }

    private void OnDisable() => ResetSwing();

    private void ResetSwing()
    {
        if (swinging && model && chop)
        {
            chop.SampleAnimation(model.gameObject, 0f);
            if (head) head.localRotation = headRestLocal;
        }
        if (chase) chase.SetAttacking(false);
        swinging = false;
    }
}
