using UnityEngine;

[DisallowMultipleComponent]
public sealed class HingedDoor : Interactable
{
    [SerializeField] private Transform hinge;
    [SerializeField] private BoxCollider leafCollider;
    [SerializeField] private bool startsLocked;
    [SerializeField, Range(-120f, 120f)] private float openAngle = -92f;
    [SerializeField, Min(0.1f)] private float travelSeconds = 0.55f;

    private readonly Collider[] overlaps = new Collider[16];
    private Quaternion closedRotation;
    private Vector3 leafCenterInHinge;
    private Quaternion leafRotationInHinge;
    private Vector3 leafHalfSize;
    private bool locked;
    private bool wantsOpen;
    private float progress;
    private float blockedUntil;

    private bool Moving => wantsOpen ? progress < 1f : progress > 0f;
    public override bool IsLocked => locked;
    public override bool CanInteract => isActiveAndEnabled && !locked && !Moving;
    public override string ActionText => locked ? "Locked"
        : Moving ? (wantsOpen ? "Opening…" : "Closing…")
        : wantsOpen ? "Close door" : "Open door";
    public override string Hint => locked ? "Find the mechanism"
        : Time.time < blockedUntil ? "Step clear of the doorway" : string.Empty;

    private void Awake()
    {
        locked = startsLocked;
        if (hinge == null || hinge.parent == null || leafCollider == null || !leafCollider.transform.IsChildOf(hinge))
        {
            Debug.LogError("Set a child hinge and its moving door-leaf collider.", this);
            enabled = false;
            return;
        }

        closedRotation = hinge.localRotation;
        Transform shape = leafCollider.transform;
        leafCenterInHinge = hinge.InverseTransformPoint(shape.TransformPoint(leafCollider.center));
        leafRotationInHinge = Quaternion.Inverse(hinge.rotation) * shape.rotation;
        Vector3 scale = shape.lossyScale;
        leafHalfSize = Vector3.Scale(leafCollider.size * 0.5f,
            new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
    }

    public override void Interact()
    {
        if (!CanInteract) return;
        if (wantsOpen && ClosingSweepBlocked())
        {
            blockedUntil = Time.time + 1.5f;
            return;
        }
        blockedUntil = 0f;
        wantsOpen = !wantsOpen;
    }

    public bool UnlockAndOpen()
    {
        if (!isActiveAndEnabled) return false;
        locked = false;
        wantsOpen = true;
        return true;
    }

    private void Update()
    {
        if (!Moving) return;
        float next = Mathf.MoveTowards(progress, wantsOpen ? 1f : 0f, Time.deltaTime / travelSeconds);
        Quaternion nextRotation = RotationAt(next);
        if (BlockedAt(nextRotation))
        {
            blockedUntil = Time.time + 1.5f;
            if (!wantsOpen) wantsOpen = true;
            return;
        }

        progress = next;
        hinge.localRotation = nextRotation;
    }

    private bool ClosingSweepBlocked()
    {
        // Sample the closing arc before starting. Update also checks for late arrivals.
        const int samples = 10;
        for (int i = 0; i <= samples; i++)
            if (BlockedAt(RotationAt(i / (float)samples))) return true;
        return false;
    }

    private Quaternion RotationAt(float fraction) => closedRotation *
        Quaternion.Euler(0f, openAngle * Mathf.SmoothStep(0f, 1f, fraction), 0f);

    private bool BlockedAt(Quaternion localRotation)
    {
        Transform parent = hinge.parent;
        Vector3 center = parent.TransformPoint(hinge.localPosition + localRotation *
            Vector3.Scale(leafCenterInHinge, hinge.localScale));
        Quaternion orientation = parent.rotation * localRotation * leafRotationInHinge;
        Vector3 safetySize = leafHalfSize + new Vector3(0.03f, 0f, 0.08f);
        int count = Physics.OverlapBoxNonAlloc(center, safetySize, overlaps, orientation,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        var candidates = overlaps;
        if (count == overlaps.Length)
        {
            candidates = Physics.OverlapBox(center, safetySize, orientation,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            count = candidates.Length;
        }
        for (int i = 0; i < count; i++)
            if (candidates[i].GetComponentInParent<CharacterController>() != null) return true;
        return false;
    }
}
