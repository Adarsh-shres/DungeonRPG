using UnityEngine;

// A single owner samples the entire Generic rig. Clips contain no agent root motion.
[System.Serializable]
public sealed class WardenMotion
{
    [SerializeField] private AnimationClip guard, watch, search, walk, chase, stagger;
    [SerializeField, Range(0.05f, 0.3f)] private float blendTime = 0.16f;
    [SerializeField, Range(0, 12)] private float leanDegrees = 5f;
    [SerializeField, Range(0, 15)] private float recoilDegrees = 9f;
    [SerializeField, Range(0, 55)] private float lookLimit = 33f;
    [SerializeField] private LayerMask groundLayers = Physics.DefaultRaycastLayers;

    private Transform model, hips, spine, head, swordHand;
    private Transform[] joints;
    private Quaternion[] previous;
    private Vector3 previousHip, previousVelocity, lean, recoil;
    private Quaternion lookOffset = Quaternion.identity;
    private AnimationClip current;
    private float phase, blendStarted, fade, struckAt = float.NegativeInfinity;
    private bool watching, wasIdle, hasIdled;
    private WardenFoot left, right;

    public void Bind(Transform rig, Transform sword)
    {
        model = rig;
        hips = rig.Find("Crypt Warden/Hips");
        spine = hips.Find("Spine");
        head = spine.Find("Head");
        // Dawnblade's mesh axes differ from the hand bone's axes. Seat the
        // handle along the curled fingers even on instances with the FBX default.
        swordHand = sword && sword.name == "Dawnblade" ? sword.parent : null;
        if (swordHand)
        {
            sword.SetLocalPositionAndRotation(
                new Vector3(-0.0036698f, -0.0165413f, -0.0139714f),
                new Quaternion(0.1681302f, 0.1951863f, 0.664847f, -0.7011513f));
        }
        joints = System.Array.FindAll(hips.GetComponentsInChildren<Transform>(),
            joint => !joint.TryGetComponent<Renderer>(out _));
        previous = new Quaternion[joints.Length];
        left = new WardenFoot(hips, "L");
        right = new WardenFoot(hips, "R");
        Reset();
    }

    public void Reset()
    {
        if (!model) return;
        current = guard;
        phase = fade = 0;
        wasIdle = watching = hasIdled = false;
        lean = previousVelocity = Vector3.zero;
        lookOffset = Quaternion.identity;
        struckAt = float.NegativeInfinity;
        left.Release();
        right.Release();
        if (guard) guard.SampleAnimation(model.gameObject, 0);
    }

    public void React(Vector3 localSource)
    {
        // Turn the struck shoulder away, with a short, limited lateral flinch.
        localSource.y = 0;
        Vector3 v = localSource.sqrMagnitude > 0.001f ? localSource.normalized : Vector3.forward;
        recoil = new Vector3(-v.z, v.x, v.x * 0.7f) * recoilDegrees;
        struckAt = Time.time;
    }

    private void Transition(AnimationClip clip, float duration)
    {
        if (clip == current) return;
        previousHip = hips.localPosition;
        for (int i = 0; i < joints.Length; i++) previous[i] = joints[i].localRotation;
        current = clip;
        blendStarted = Time.time;
        fade = duration;
    }

    // Swept hit checks and rendering must use the same wrist pose.
    internal void SamplePose(AnimationClip clip, float time)
    {
        clip.SampleAnimation(model.gameObject, Mathf.Clamp(time, 0, clip.length));
        // The strikes were baked with 18 degrees of forward tilt in the
        // socket. Put that tilt in the wrist before blending so the blade
        // follows the authored swing. Keep a higher guard during locomotion.
        if (swordHand && clip != guard && clip != watch && clip != search && clip != chase && clip != walk)
            swordHand.localRotation *= Quaternion.AngleAxis(18f, Vector3.right);
    }

    // Open the elbow and silhouette the raised blade beside the head. This layer
    // fades completely before the collision sweep starts.
    public void WindUp(float weight, float bank)
    {
        if (weight <= 0 || !swordHand) return;
        Transform arm = swordHand.parent.parent;
        Vector3 axis = model.forward;
        arm.rotation = Quaternion.AngleAxis(-10f * weight, axis) * arm.rotation;
        swordHand.rotation = Quaternion.AngleAxis(bank * weight, axis) * swordHand.rotation;
        hips.position -= model.up * (.045f * weight);
    }

    // Add a sharp upper-body recoil over the regular deflect, leaving both feet planted.
    public void Recoil(float seconds)
    {
        float kick = Mathf.SmoothStep(0, 1, seconds / .105f)
            * (1 - Mathf.SmoothStep(0, 1, (seconds - .105f) / .38f));
        spine.rotation = model.rotation * Quaternion.Euler(-17 * kick, 13 * kick, 5 * kick)
            * Quaternion.Inverse(model.rotation) * spine.rotation;
    }

    public void Sample(AnimationClip clip, float time, float duration)
    {
        if (!clip) return;
        Transition(clip, duration);
        SamplePose(clip, time);
        if (Time.time - blendStarted >= fade) return;
        float weight = Mathf.SmoothStep(0, 1, (Time.time - blendStarted) / fade);
        hips.localPosition = Vector3.Lerp(previousHip, hips.localPosition, weight);
        for (int i = 0; i < joints.Length; i++)
            joints[i].localRotation = Quaternion.Slerp(previous[i], joints[i].localRotation, weight);
    }

    public void RecoverGuard(float duration)
    {
        Sample(guard, 0, duration);
    }

    public void Tick(EnemyStateMachine brain, EnemyPoise poise)
    {
        if (poise && poise.Broken && stagger)
        {
            Sample(stagger, (1 - poise.Fill) * stagger.length, 0.11f);
            return;
        }

        var state = brain.CurrentState;
        float speed = brain.MoveSpeed;
        bool idle = state == EnemyStateMachine.State.Idle;
        if (idle && !wasIdle)
        {
            watching = hasIdled && !watching;
            hasIdled = true;
        }
        wasIdle = idle;
        bool moving = speed > 0.06f && (brain.AdjustingRange || state == EnemyStateMachine.State.Walk ||
            state == EnemyStateMachine.State.Search || state == EnemyStateMachine.State.Chase);
        bool running = moving && !brain.AdjustingRange && state == EnemyStateMachine.State.Chase;
        AnimationClip clip;
        if (moving) clip = running ? chase : walk;
        else if (state == EnemyStateMachine.State.Search) clip = search;
        else
        {
            if (idle && phase >= 1 && (current == guard || current == watch))
            {
                phase = 0;
                watching = !watching;
            }
            clip = idle && watching && watch ? watch : guard;
        }

        if (!clip) return;
        // Keep the same support leg across a walk/run change. Advance in strides per metre.
        if (clip != current && !(moving && (current == walk || current == chase))) phase = 0;
        float rate = moving ? speed / (running ? 2f : 1.18f) : 1f / clip.length;
        if (brain.AdjustingRange && Vector3.Dot(brain.Velocity, brain.transform.forward) < -.4f) rate = -rate;
        phase = Mathf.Repeat(phase, 1) + rate * Time.deltaTime;
        Sample(clip, Mathf.Repeat(phase, 1) * clip.length, blendTime);
    }

    public void Finish(EnemyStateMachine brain, Vector3? aim, bool attacking, bool broken)
    {
        float dt = Time.deltaTime;
        Transform root = brain.transform;
        Vector3 velocity = brain.Velocity;
        Vector3 force = root.InverseTransformDirection((velocity - previousVelocity) / Mathf.Max(0.001f, dt));
        previousVelocity = velocity;
        Vector3 bank = Vector3.ClampMagnitude(new Vector3(force.z, 0, -force.x) / 12f, 1);
        lean = Vector3.Lerp(lean, bank * leanDegrees, 1 - Mathf.Exp(-9f * dt));
        float t = Time.time - struckAt;
        float flinch = Mathf.SmoothStep(0, 1, t / .065f) * (1 - Mathf.SmoothStep(0, 1, (t - .065f) / .26f));
        // Keep the actual sampled weapon arc authoritative during attacks.
        if (!broken && !attacking)
            spine.localRotation *= Quaternion.Euler(lean + recoil * flinch);
        else if (attacking && !broken)
            head.localRotation *= Quaternion.Euler(recoil * (0.6f * flinch));

        Quaternion goal = Quaternion.identity;
        if (aim.HasValue && !broken)
        {
            Vector3 dir = root.InverseTransformDirection(aim.Value - head.position);
            if (dir.sqrMagnitude > 0.001f && dir.z > 0)
            {
                Quaternion desired = Quaternion.RotateTowards(Quaternion.identity, Quaternion.LookRotation(dir), lookLimit);
                goal = Quaternion.Inverse(head.rotation) * root.rotation * desired;
            }
        }
        lookOffset = Quaternion.RotateTowards(lookOffset, goal, dt * 145f);
        head.localRotation *= lookOffset;

        left.Ground(root, groundLayers);
        right.Ground(root, groundLayers);
    }
}
