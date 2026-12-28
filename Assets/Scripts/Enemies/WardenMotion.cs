using UnityEngine;

// The Generic rig is sampled in-place. Only the agent may move the enemy root.
[System.Serializable]
public sealed class WardenMotion
{
    [SerializeField] private AnimationClip guard;
    [SerializeField] private AnimationClip watch;
    [SerializeField] private AnimationClip search;
    [SerializeField] private AnimationClip walk;
    [SerializeField] private AnimationClip chase;
    [SerializeField, Range(0f, 0.3f)] private float blendTime = 0.16f;

    private Transform model, hips;
    private Transform[] joints;
    private Quaternion[] previous, rest;
    private Vector3 previousHip, restHip;
    private AnimationClip current;
    private float phase, blendStarted;
    private bool watching, wasIdle, hasIdled;

    public void Bind(Transform rig)
    {
        model = rig;
        hips = rig.Find("Crypt Warden/Hips");
        if (!hips) return;
        joints = System.Array.FindAll(hips.GetComponentsInChildren<Transform>(),
            joint => !joint.TryGetComponent<Renderer>(out _));
        previous = new Quaternion[joints.Length];
        rest = new Quaternion[joints.Length];
        restHip = hips.localPosition;
        for (int i = 0; i < joints.Length; i++) rest[i] = joints[i].localRotation;
    }

    public void ResetPose()
    {
        current = null;
        if (!hips) return;
        hips.localPosition = restHip;
        for (int i = 0; i < joints.Length; i++) joints[i].localRotation = rest[i];
    }

    public void BeginStrike()
    {
        Capture();
        current = null;
    }

    public void Tick(EnemyStateMachine brain)
    {
        if (!hips) return;
        var state = brain.CurrentState;
        float speed = brain.MoveSpeed;
        bool idle = state == EnemyStateMachine.State.Idle;
        if (idle && !wasIdle)
        {
            watching = hasIdled && !watching;
            hasIdled = true;
        }
        wasIdle = idle;
        bool moving = speed > 0.08f && (state == EnemyStateMachine.State.Walk ||
            state == EnemyStateMachine.State.Search || state == EnemyStateMachine.State.Chase);
        bool running = moving && state == EnemyStateMachine.State.Chase;
        AnimationClip clip;
        if (moving) clip = running ? chase : walk;
        else if (state == EnemyStateMachine.State.Search) clip = search;
        else
        {
            if (idle && current && phase >= current.length && (current == guard || current == watch))
            {
                phase = 0;
                watching = !watching;
            }
            clip = idle && watching && watch ? watch : guard;
        }

        if (!clip) return;
        if (current != clip)
        {
            Capture();
            current = clip;
            phase = 0;
        }

        // One authored stride covers 2 metres running or 1.18 metres walking.
        phase += moving ? speed * Time.deltaTime * clip.length / (running ? 2f : 1.18f) : Time.deltaTime;
        clip.SampleAnimation(model.gameObject, Mathf.Repeat(phase, clip.length));
        BlendIn();
    }

    private void Capture()
    {
        if (!hips) return;
        previousHip = hips.localPosition;
        for (int i = 0; i < joints.Length; i++) previous[i] = joints[i].localRotation;
        blendStarted = Time.time;
    }

    public void BlendIn()
    {
        if (!hips || blendTime <= 0 || Time.time - blendStarted >= blendTime) return;
        float t = Mathf.SmoothStep(0, 1, (Time.time - blendStarted) / blendTime);
        hips.localPosition = Vector3.Lerp(previousHip, hips.localPosition, t);
        for (int i = 0; i < joints.Length; i++)
            joints[i].localRotation = Quaternion.Slerp(previous[i], joints[i].localRotation, t);
    }
}
