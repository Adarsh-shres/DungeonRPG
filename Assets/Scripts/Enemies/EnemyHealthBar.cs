using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent, RequireComponent(typeof(EnemyHealth))]
public sealed class EnemyHealthBar : MonoBehaviour
{
    [SerializeField, Min(0)] float height = 2.2f;
    const float Scale = .005f;
    const float Width = 196;
    static readonly Color Ink = new Color32(26, 17, 22, 250);
    static readonly Color Brass = new Color32(189, 145, 87, 255);
    static readonly Color Amber = new Color32(255, 195, 67, 255);
    static readonly Color Hot = new Color32(255, 99, 41, 255);
    EnemyHealth health;
    EnemyPoise poise;
    Camera viewCamera;
    RectTransform bar;
    Image life, trail, posture, jewel;
    float shown, slow = 1;

    public Vector3 BarCenter => transform.TransformPoint(Vector3.up * height);
    public Vector3 DamageAnchor(Vector3 right) => BarCenter + right *
        ((Width * Scale * .5f + .10f) * Mathf.Abs(transform.lossyScale.x));

    void Awake()
    {
        health = GetComponent<EnemyHealth>();
        poise = GetComponent<EnemyPoise>();
        var go = new GameObject("Enemy status", typeof(RectTransform), typeof(Canvas));
        bar = (RectTransform)go.transform;
        bar.SetParent(transform, false);
        bar.localPosition = Vector3.up * height;
        bar.localScale = Vector3.one * Scale;
        bar.sizeDelta = new Vector2(Width, 36);
        go.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;

        Box("Rim", Width, 17, 6, Brass);
        Box("Health track", 193, 14, 6, Ink);
        trail = Box("Recent damage", 188, 9, 6, new Color32(255, 174, 120, 255));
        life = Box("Health", 188, 9, 6, new Color32(213, 47, 57, 255));
        foreach (int side in new[] {-1, 1})
        {
            Box("Finial", 12, 12, 6, Ink, side * 98, true);
            Box("Inlay", 7, 7, 6, Brass, side * 98, true);
        }
        if (poise)
        {
            Box("Poise track", 161, 12, -10, Ink);
            posture = Box("Poise", 0, 6, -10, Amber);
            Box("Setting", 13, 13, -10, Ink, 0, true);
            jewel = Box("Break indicator", 8, 8, -10, Brass, 0, true);
        }
        if (!TryGetComponent<EnemyDamagePopup>(out _)) gameObject.AddComponent<EnemyDamagePopup>();
    }

    void OnEnable() => bar.gameObject.SetActive(true);
    void OnDisable() => bar.gameObject.SetActive(false);

    void LateUpdate()
    {
        if (!viewCamera || !viewCamera.isActiveAndEnabled) viewCamera = Camera.main;
        if (viewCamera) bar.rotation = viewCamera.transform.rotation;
        float hp = (float)health.CurrentHealth / health.MaxHealth;
        slow = Mathf.MoveTowards(Mathf.Max(slow, hp), hp, Time.deltaTime * .62f);
        SetHealth(life, hp);
        SetHealth(trail, slow);
        if (!poise) return;
        shown = poise.Broken ? poise.Fill : Mathf.MoveTowards(shown, poise.Fill, Time.deltaTime * 4);
        posture.rectTransform.sizeDelta = new Vector2(155 * shown, poise.Broken ? 9 : 6);
        posture.color = poise.Broken ? Hot : Color.Lerp(Amber, Hot, Mathf.InverseLerp(.55f, 1, shown));
        jewel.color = poise.Broken ? Color.white : Color.Lerp(Brass, Amber, shown);
        jewel.rectTransform.localScale = Vector3.one * (poise.Broken ? 1.45f : 1f);
    }

    static void SetHealth(Image image, float value)
    {
        image.rectTransform.sizeDelta = new Vector2(188 * value, 9);
        image.rectTransform.anchoredPosition = new Vector2(94 * (value - 1), 6);
    }

    Image Box(string label, float width, float h, float y, Color color, float x = 0, bool diamond = false)
    {
        var image = new GameObject(label, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        var rect = image.rectTransform;
        rect.SetParent(bar, false);
        rect.sizeDelta = new Vector2(width, h);
        rect.anchoredPosition = new Vector2(x, y);
        if (diamond) rect.localRotation = Quaternion.Euler(0, 0, 45);
        return image;
    }
}
