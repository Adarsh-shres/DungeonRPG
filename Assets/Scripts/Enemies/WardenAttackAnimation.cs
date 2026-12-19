using UnityEngine;

[DisallowMultipleComponent, RequireComponent(typeof(EnemyChase))]
public sealed class WardenAttackAnimation : MonoBehaviour
{
    [SerializeField] private Transform model;
    [SerializeField] private AnimationClip chop;
    [SerializeField, Min(0f)] private float reach = 2.1f;
    [SerializeField, Min(0f)] private float recovery = 1.2f;

    private EnemyChase chase;
    private EnemyPoise poise;
    private bool swinging;
    private float started, ready;

    private void Awake()
    {
        chase = GetComponent<EnemyChase>();
        poise = GetComponent<EnemyPoise>();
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
            if (Time.time < ready) return;
            Vector3 delta = chase.Target.position - transform.position;
            if (delta.sqrMagnitude > reach * reach ||
                Vector3.Dot(transform.forward, delta.normalized) < 0.7f) return;

            Vector3 origin = transform.position + Vector3.up;
            if (Physics.Raycast(origin, delta.normalized, out RaycastHit hit, delta.magnitude,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                && !hit.transform.IsChildOf(chase.Target)) return;

            swinging = true;
            started = Time.time;
            ready = started + chop.length + recovery;
        }

        // The clip only drives the upper body. Navigation and poise own the roots.
        float elapsed = Time.time - started;
        if (elapsed >= chop.length) ResetSwing();
        else chop.SampleAnimation(model.gameObject, elapsed);
    }

    private void OnDisable() => ResetSwing();

    private void ResetSwing()
    {
        if (swinging && model && chop) chop.SampleAnimation(model.gameObject, 0f);
        swinging = false;
    }
}
