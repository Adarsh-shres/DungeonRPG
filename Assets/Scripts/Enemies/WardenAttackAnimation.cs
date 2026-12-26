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

    [Header("Wind-up cue")]
    [SerializeField] private Color cueColor = new Color(1f, 0.72f, 0.28f);
    [SerializeField, Min(0f)] private float cueDuration = 0.46f;

    private LineRenderer cue;
    private Material cueMaterial;
    private Texture2D cueTexture;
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
    private const float DeflectDuration = 0.28f;
    private float deflectStarted = float.NegativeInfinity;
    private float deflectPose;

    private void Awake()
    {
        chase = GetComponent<EnemyChase>();
        poise = GetComponent<EnemyPoise>();
        CreateCue();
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
        if (!chase.isActiveAndEnabled || !chase.Target)
        {
            ResetSwing();
            return;
        }

        if (deflectPose > 0f)
        {
            float progress = (Time.time - deflectStarted) / DeflectDuration;
            if (progress >= 1f) ResetSwing();
            else
            {
                // Ease the blade back from the contact pose without sampling damage again.
                chop.SampleAnimation(model.gameObject, deflectPose * (1f - Mathf.SmoothStep(0f, 1f, progress)));
                AimHead();
            }
            return;
        }

        if (poise && poise.Broken)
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
                float sample = Mathf.Lerp(from, to, (float)i / steps);
                chop.SampleAnimation(model.gameObject, sample);
                if (CheckBlade(sample)) return;
            }
        }
        lastSample = elapsed;
        if (elapsed >= chop.length) ResetSwing();
        else
        {
            chop.SampleAnimation(model.gameObject, elapsed);
            AimHead();
            UpdateCue(elapsed);
        }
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
        float end = damageStart * chop.length - 0.045f;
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
                deflectPose = Mathf.Max(0.001f, sample);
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

    private void OnDisable() => ResetSwing();

    private void ResetSwing()
    {
        if (cue) cue.enabled = false;
        if (swinging && model && chop)
        {
            chop.SampleAnimation(model.gameObject, 0f);
            if (head) head.localRotation = headRestLocal;
        }
        if (chase) chase.SetAttacking(false);
        swinging = false;
        deflectPose = 0f;
    }
}
