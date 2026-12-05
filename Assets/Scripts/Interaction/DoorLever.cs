using UnityEngine;

[DisallowMultipleComponent]
public sealed class DoorLever : Interactable
{
    [SerializeField] private HingedDoor linkedDoor;
    [SerializeField] private Transform pivot;
    [SerializeField] private GameObject releasedIndicator;
    [SerializeField] private GameObject pulledIndicator;
    [SerializeField, Range(-120f, 120f)] private float pullAngle = -65f;
    [SerializeField, Min(0.1f)] private float pullSeconds = 0.35f;

    private Quaternion restingRotation;
    private bool pulled;
    private float progress;

    public override bool CanInteract => !pulled && linkedDoor != null && linkedDoor.isActiveAndEnabled;
    public override string ActionText => pulled ? "Lever pulled" : CanInteract ? "Pull lever" : "Disconnected";

    private void Awake()
    {
        if (pivot != null) restingRotation = pivot.localRotation;
        SetIndicators();
    }

    public override void Interact()
    {
        if (!isActiveAndEnabled || !CanInteract || !linkedDoor.UnlockAndOpen()) return;
        pulled = true;
        SetIndicators();
    }

    private void Update()
    {
        if (!pulled || pivot == null || progress >= 1f) return;
        progress = Mathf.MoveTowards(progress, 1f, Time.deltaTime / pullSeconds);
        pivot.localRotation = restingRotation * Quaternion.Euler(pullAngle * Mathf.SmoothStep(0f, 1f, progress), 0f, 0f);
    }

    private void SetIndicators()
    {
        if (releasedIndicator != null) releasedIndicator.SetActive(!pulled);
        if (pulledIndicator != null) pulledIndicator.SetActive(pulled);
    }
}
