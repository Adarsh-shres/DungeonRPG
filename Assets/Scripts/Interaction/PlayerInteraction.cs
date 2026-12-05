using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

[DisallowMultipleComponent]
public sealed class PlayerInteraction : MonoBehaviour
{
    [SerializeField] private Camera viewCamera;
    [SerializeField, Min(0.1f)] private float reach = 2.6f;
    [SerializeField] private InteractionPrompt prompt;

    private readonly RaycastHit[] hits = new RaycastHit[16];

    private void Awake()
    {
        if (viewCamera == null) viewCamera = GetComponentInChildren<Camera>();
    }

    private void OnDisable()
    {
        if (prompt != null) prompt.Show(null);
    }

    private void Update()
    {
        if (viewCamera == null || !Application.isFocused || Cursor.lockState != CursorLockMode.Locked)
        {
            if (prompt != null) prompt.Show(null);
            return;
        }

        UpdateInteraction(InteractPressed());
    }

    private void UpdateInteraction(bool interactPressed)
    {
        var target = FindInView();
        if (interactPressed && target != null && target.CanInteract) target.Interact();
        if (prompt != null) prompt.Show(target);
    }

    private Interactable FindInView()
    {
        var ray = viewCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f));
        ray.origin = viewCamera.transform.position;
        int count = Physics.RaycastNonAlloc(ray, hits, reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        var candidates = hits;
        if (count == hits.Length)
        {
            candidates = Physics.RaycastAll(ray, reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            count = candidates.Length;
        }

        Collider nearest = null;
        float distance = reach;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = candidates[i];
            if (hit.distance > distance || hit.collider.transform.IsChildOf(transform)) continue;
            nearest = hit.collider;
            distance = hit.distance;
        }
        var target = nearest != null ? nearest.GetComponentInParent<Interactable>() : null;
        return target != null && target.isActiveAndEnabled ? target : null;
    }

    private static bool InteractPressed()
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current?.eKey.wasPressedThisFrame ?? false;
#elif ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKeyDown(KeyCode.E);
#else
        return false;
#endif
    }
}
