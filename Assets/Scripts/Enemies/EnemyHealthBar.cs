using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
[RequireComponent(typeof(EnemyHealth))]
public sealed class EnemyHealthBar : MonoBehaviour
{
    private const float WorldScale = 0.01f;
    private const float BarWidth = 90f;
    private const float DamageGap = 0.08f;

    [SerializeField, Min(0f)] private float height = 2.2f;

    private EnemyHealth health;
    private Camera viewCamera;
    private RectTransform bar;
    private RectTransform fill;

    private void Awake()
    {
        health = GetComponent<EnemyHealth>();

        var barObject = new GameObject("Health Bar Visual", typeof(RectTransform), typeof(Canvas));
        bar = (RectTransform)barObject.transform;
        bar.SetParent(transform, false);
        bar.localPosition = Vector3.up * height;
        bar.localScale = Vector3.one * WorldScale;
        bar.sizeDelta = new Vector2(BarWidth, 12f);
        barObject.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;

        RectTransform background = CreateImage("Background", bar, new Color32(35, 20, 20, 255));
        fill = CreateImage("Fill", background, new Color32(225, 65, 65, 255));
        fill.offsetMin = new Vector2(2f, 2f);
        fill.offsetMax = new Vector2(-2f, -2f);

        // Existing scene instances get the default display without requiring scene edits.
        if (!TryGetComponent<EnemyDamagePopup>(out _)) gameObject.AddComponent<EnemyDamagePopup>();
    }

    private void OnEnable() => bar.gameObject.SetActive(true);

    private void OnDisable() => bar.gameObject.SetActive(false);

    public Vector3 BarCenter => transform.TransformPoint(Vector3.up * height);

    public Vector3 DamageAnchor(Vector3 cameraRight) => BarCenter + cameraRight *
        ((BarWidth * WorldScale * 0.5f + DamageGap) * Mathf.Abs(transform.lossyScale.x));

    private void LateUpdate()
    {
        if (viewCamera == null || !viewCamera.isActiveAndEnabled) viewCamera = Camera.main;
        if (viewCamera != null) bar.rotation = viewCamera.transform.rotation;

        float fraction = Mathf.Clamp01(health.CurrentHealth / (float)health.MaxHealth);
        float innerWidth = bar.rect.width - 4f;
        fill.offsetMax = new Vector2(-2f - innerWidth * (1f - fraction), -2f);
    }

    private static RectTransform CreateImage(string name, RectTransform parent, Color color)
    {
        var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        RectTransform rect = image.rectTransform;
        rect.SetParent(parent, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        return rect;
    }
}
