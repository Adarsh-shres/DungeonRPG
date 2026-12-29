using UnityEngine;

[DisallowMultipleComponent, RequireComponent(typeof(EnemyStateMachine))]
public sealed class WardenAttackAnimation : MonoBehaviour
{
    [SerializeField] private Transform model;
    [SerializeField] private AnimationClip chop;
    [SerializeField] private AnimationClip followUp;
    [SerializeField] private AnimationClip thrust, diagonal, heavy, reverse, deflect;
    [SerializeField] private bool useVariations = true;
    [SerializeField] private WardenMotion motion = new WardenMotion();
    [SerializeField, Min(0f)] private float reach = 1.9f;
    [SerializeField, Min(0f)] private float recovery = 1.2f;

    [Header("Sword contact")]
    [SerializeField] private Transform sword;
    [SerializeField] private Vector3 bladeBase;
    [SerializeField] private Vector3 bladeTip;
    [SerializeField, Min(0.01f)] private float bladeRadius = 0.061f;
    [SerializeField, Min(1)] private int damage = 20;
    [SerializeField, Range(0, 1)] private float damageStart = 0.553f;
    [SerializeField, Range(0, 1)] private float damageEnd = 0.68f;

    [Header("Wind-up cue")]
    [SerializeField] private Color cueColor = new Color(1f, 0.72f, 0.28f);
    [SerializeField, Min(0f)] private float cueDuration = 0.46f;

    private LineRenderer cue;
    private Material cueMaterial;
    private Texture2D cueTexture;
    private readonly Collider[] contacts = new Collider[16];
    private Transform gazeTarget, gazeCamera;
    private Quaternion committedFacing;
    private EnemyStateMachine chase;
    private EnemyPoise poise;
    private EnemyHealth vitality;
    private AnimationClip strike, continuation;
    private float started, lastSample, windowStart, windowEnd, recoveryScale = 1;
    private float deflectStarted, deflectPose;
    private bool hitThisSwing, parried;
    private int sequence;

    public float Reach => reach;
    public float Recovery => recovery * recoveryScale;
    public bool Configured => model && chop && sword;
    public bool Swinging { get; private set; }
    public bool CanFollowUp => continuation && !parried;

    private void Awake()
    {
        chase = GetComponent<EnemyStateMachine>();
        poise = GetComponent<EnemyPoise>();
        vitality = GetComponent<EnemyHealth>();
        CreateCue();
        if (model) motion.Bind(model, sword);
    }

    private void OnEnable()
    {
        if (vitality) vitality.OnHealthDamaged += React;
        motion.Reset();
        sequence = 0;
    }

    private void OnDisable()
    {
        if (vitality) vitality.OnHealthDamaged -= React;
        CancelSwing();
    }

    private void React(EnemyHealth.DamageResult hit)
    {
        Vector3 source = hit.Point ?? (chase.Target ? chase.Target.position : transform.position + transform.forward);
        motion.React(transform.InverseTransformPoint(source));
    }

    // The FSM chooses whether another strike is legal. This component chooses the choreography.
    public void BeginSwing(bool second)
    {
        if (second)
        {
            if (reverse && continuation == reverse) Select(reverse, .50f, .66f, 1.13f);
            else Select(followUp, .49f, .675f, 1f);
        }
        else
        {
            int opener = useVariations ? sequence++ % 4 : 0;
            if (opener == 1 && thrust) Select(thrust, .466f, .64f, .86f);
            else if (opener == 2 && diagonal) Select(diagonal, .51f, .69f, 1.05f, reverse);
            else if (opener == 3 && heavy) Select(heavy, .55f, .69f, 1.32f);
            else Select(chop, damageStart, damageEnd, 1f, followUp);
        }

        // Never re-aim at the player mid-swing, including on the optional second cut.
        committedFacing = transform.rotation;
        Swinging = true;
        parried = hitThisSwing = false;
        lastSample = 0f;
        started = Time.time;
    }

    private void Select(AnimationClip clip, float from, float to, float recoveryMultiplier,
        AnimationClip next = null)
    {
        strike = clip;
        continuation = next;
        windowStart = from;
        windowEnd = to;
        recoveryScale = recoveryMultiplier;
    }

    private void LateUpdate()
    {
        if (!model || !chase.isActiveAndEnabled) return;
        bool broken = poise && poise.Broken;
        if (Swinging && (broken || !chase.Target || !chase.Target.gameObject.activeInHierarchy))
            CancelSwing();

        Vector3? aim = null;
        if (!broken && chase.SeesTarget && chase.Target)
        {
            if (gazeTarget != chase.Target)
            {
                gazeTarget = chase.Target;
                var camera = gazeTarget.GetComponentInChildren<Camera>();
                gazeCamera = camera ? camera.transform : null;
            }
            aim = gazeCamera ? gazeCamera.position : gazeTarget.position + Vector3.up * 1.55f;
        }

        if (Swinging) AdvanceStrike();
        else motion.Tick(chase, poise);
        motion.Finish(chase, aim, Swinging, broken);
    }

    private void AdvanceStrike()
    {
        transform.rotation = committedFacing;
        if (parried)
        {
            float time = Time.time - deflectStarted;
            if (deflect) motion.Sample(deflect, time, .095f);
            else motion.Sample(strike, Mathf.Lerp(deflectPose, 0, Mathf.SmoothStep(0, 1, time / .32f)), 0);
            if (time >= (deflect ? deflect.length : .32f)) EndSwing();
            return;
        }

        float elapsed = Time.time - started;
        float from = Mathf.Max(lastSample, windowStart * strike.length);
        float to = Mathf.Min(elapsed, windowEnd * strike.length);
        if (!hitThisSwing && to > from)
        {
            // Bound the gap between capsule poses even on a long frame. At peak blade
            // speed (~24 m/s), 240 Hz leaves less than one sword capsule diameter.
            int steps = Mathf.CeilToInt((to - from) * 240f);
            for (int i = 1; i <= steps && !hitThisSwing; i++)
            {
                float sample = Mathf.Lerp(from, to, (float)i / steps);
                motion.SamplePose(strike, sample);
                if (CheckBlade(sample)) return;
            }
        }
        lastSample = elapsed;
        motion.Sample(strike, elapsed, .145f);
        UpdateCue(elapsed);
        if (elapsed >= strike.length) EndSwing();
    }

    private void EndSwing()
    {
        if (cue) cue.enabled = false;
        Swinging = false;
    }

    public void CancelSwing()
    {
        EndSwing();
        continuation = null;
        recoveryScale = 1;
    }

    private void CreateCue()
    {
        if (!sword) return;
        Shader shader = Shader.Find("Sprites/Default");
        if (!shader) return;

        cueTexture = CreateGlowTexture();
        cueMaterial = new Material(shader) { mainTexture = cueTexture };
        GameObject glow = new GameObject("Sword wind-up glow");
        glow.transform.SetParent(sword, false);
        cue = glow.AddComponent<LineRenderer>();
        cue.sharedMaterial = cueMaterial;
        cue.useWorldSpace = true;
        cue.positionCount = 2;
        cue.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        cue.receiveShadows = false;
        cue.enabled = false;
    }

    // Stretch a soft halo and four-point glint across the blade in one draw.
    private static Texture2D CreateGlowTexture()
    {
        const int width = 256, height = 128;
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            name = "Warden blade halo",
            wrapMode = TextureWrapMode.Clamp
        };
        var pixels = new Color32[width * height];
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            float u = (x + 0.5f) / width;
            float v = Mathf.Abs((y + 0.5f) / height - 0.5f) * 2f;
            float dx = Mathf.Abs(u - 0.78f) * 4f;
            float taper = Mathf.SmoothStep(0f, 1f, u * 5f)
                * Mathf.SmoothStep(0f, 1f, (1f - u) * 4f);
            float halo = Mathf.Exp(-v * v * 6f) * taper;
            float core = Mathf.Exp(-v * v * 65f) * taper;
            float flash = Mathf.Exp(-12f * (dx * dx + v * v));
            float rays = Mathf.Pow(Mathf.Clamp01(1f - dx - v - 32f * dx * v), 2f);
            float intensity = Mathf.Clamp01(core * 0.75f + flash + rays * 3f);
            Color pixel = Color.Lerp(new Color(1f, 0.45f, 0.08f), Color.white, intensity);
            pixel.a = Mathf.Clamp01(halo * 0.56f + core * 0.45f + flash * 0.6f + rays * 4f);
            pixels[y * width + x] = pixel;
        }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return texture;
    }

    private void UpdateCue(float elapsed)
    {
        if (!cue) return;
        // Give the player a readable preview before the earliest damaging pose.
        float end = windowStart * strike.length - 0.045f;
        float begin = Mathf.Max(0f, end - cueDuration);
        cue.enabled = elapsed > begin && elapsed < end;
        if (!cue.enabled) return;

        Vector3 tip = sword.TransformPoint(bladeTip);
        Vector3 root = sword.TransformPoint(bladeBase);
        Vector3 center = (root + tip) * 0.5f;
        // Lift the ribbon just off the blade surface to avoid flickering against the mesh.
        Vector3 offset = gazeCamera ? (gazeCamera.position - center).normalized * 0.075f : Vector3.zero;
        cue.SetPosition(0, Vector3.Lerp(root, tip, 0.02f) + offset);
        cue.SetPosition(1, tip + (tip - root) * 0.12f + offset);

        float progress = Mathf.InverseLerp(begin, end, elapsed);
        float envelope = Mathf.SmoothStep(0f, 1f, progress / 0.22f)
            * (1f - Mathf.SmoothStep(0f, 1f, (progress - 0.72f) / 0.28f));
        float pulse = Mathf.Sin(progress * Mathf.PI);
        Color glow = Color.Lerp(cueColor, Color.white, 0.85f * pulse * pulse);
        glow.a = cueColor.a;
        glow.a *= envelope * 0.95f;
        cue.startColor = cue.endColor = glow;
        cue.widthMultiplier = Mathf.Lerp(0.2f, 0.48f, pulse);
    }

    private void OnDestroy()
    {
        if (cue) Destroy(cue.gameObject);
        if (cueMaterial) Destroy(cueMaterial);
        if (cueTexture) Destroy(cueTexture);
    }

    private bool CheckBlade(float sample)
    {
        Vector3 start = sword.TransformPoint(bladeBase);
        Vector3 end = sword.TransformPoint(bladeTip);
        int count = Physics.OverlapCapsuleNonAlloc(start, end, bladeRadius, contacts,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Collider contact = contacts[i];
            if (!contact.transform.IsChildOf(chase.Target)) continue;
            if (!chase.Target.TryGetComponent(out PlayerHealth health) || health.CurrentHealth <= 0) continue;

            Vector3 chest = transform.position + Vector3.up;
            if (Physics.Linecast(chest, chase.Target.position + Vector3.up, out RaycastHit block,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                && !block.transform.IsChildOf(chase.Target)) return false;

            hitThisSwing = true;
            if (chase.Target.TryGetComponent(out FirstPersonAttack fighter) && fighter.TryParry(transform.position))
            {
                if (cue) cue.enabled = false;
                parried = true;
                deflectPose = sample;
                deflectStarted = Time.time;
                if (poise) poise.ApplyParryPressure();

                Vector3 blade = end - start;
                float along = Mathf.Clamp01(Vector3.Dot(contact.bounds.center - start, blade)
                    / Mathf.Max(0.0001f, blade.sqrMagnitude));
                fighter.ShowParryClash(start + blade * along);
                return true;
            }

            health.TakeDamage(damage);
            return false;
        }
        return false;
    }

}
