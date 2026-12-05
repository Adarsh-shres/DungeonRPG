using System.Globalization;
using TMPro;
using UnityEngine;

internal sealed class DamageNumberVisual : MonoBehaviour
{
    private TextMeshProUGUI label;
    private EnemyHealthBar anchor;
    private Camera viewCamera;
    private Vector3 position;
    private Color color;
    private float startedAt;
    private float lifetime;
    private float rise;

    public static DamageNumberVisual Create()
    {
        // A scene-root object survives the enemy GameObject being disabled on death.
        var root = new GameObject("Damage Number", typeof(RectTransform), typeof(Canvas));
        root.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        root.transform.localScale = Vector3.one * 0.01f;
        ((RectTransform)root.transform).sizeDelta = new Vector2(180f, 64f);

        var child = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
        child.transform.SetParent(root.transform, false);
        var visual = root.AddComponent<DamageNumberVisual>();
        visual.label = child.GetComponent<TextMeshProUGUI>();
        visual.label.raycastTarget = false;
        visual.label.richText = false;
        var rect = visual.label.rectTransform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        return visual;
    }

    public void Show(int amount, TMP_FontAsset font, Color tint, float size, float duration,
        Vector3 worldPosition, float riseAmount, EnemyHealthBar followBar, bool critical)
    {
        position = worldPosition;
        anchor = followBar;
        color = tint;
        startedAt = Time.time;
        lifetime = Mathf.Max(0.1f, duration);
        rise = riseAmount;
        ((RectTransform)transform).pivot = new Vector2(critical ? 0.5f : 0f, 0.5f);
        label.font = font;
        label.fontSize = size;
        label.fontStyle = critical ? FontStyles.Bold : FontStyles.Normal;
        label.alignment = critical ? TextAlignmentOptions.Center : TextAlignmentOptions.Left;
        label.text = amount.ToString(CultureInfo.InvariantCulture);
        UpdateVisual(0f);
    }

    private void LateUpdate()
    {
        float progress = (Time.time - startedAt) / lifetime;
        if (progress >= 1f)
        {
            Destroy(gameObject);
            return;
        }
        UpdateVisual(progress);
    }

    private void UpdateVisual(float progress)
    {
        if (viewCamera == null || !viewCamera.isActiveAndEnabled) viewCamera = Camera.main;
        Vector3 right = viewCamera != null ? viewCamera.transform.right : Vector3.right;
        if (anchor != null && anchor.isActiveAndEnabled) position = anchor.DamageAnchor(right);
        transform.position = position + Vector3.up * (rise * progress);
        if (viewCamera != null) transform.rotation = viewCamera.transform.rotation;
        float opacity = 1f - Mathf.InverseLerp(0.45f, 1f, progress);
        label.color = new Color(color.r, color.g, color.b, color.a * opacity);
    }
}
