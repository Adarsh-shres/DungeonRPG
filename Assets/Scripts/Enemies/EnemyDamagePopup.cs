using TMPro;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(EnemyHealth))]
public sealed class EnemyDamagePopup : MonoBehaviour
{
    [SerializeField] private TMP_FontAsset font;
    [SerializeField, Min(0.1f)] private float normalDuration = 0.85f;
    [SerializeField, Min(0.1f)] private float criticalDuration = 1.25f;
    [SerializeField, Min(0.1f)] private float normalSize = 22f;
    [SerializeField, Min(0.1f)] private float criticalSize = 38f;
    [SerializeField, Min(0f)] private float criticalRise = 0.7f;
    [SerializeField] private Color normalColor = Color.white;
    [SerializeField] private Color criticalColor = new Color(1f, 0.76f, 0.25f);

    private EnemyHealth health;
    private EnemyHealthBar healthBar;
    private DamageNumberVisual latestNormal;
    private bool warnedAboutFont;

    private void Awake()
    {
        health = GetComponent<EnemyHealth>();
        healthBar = GetComponent<EnemyHealthBar>();
    }

    private void OnEnable() => health.OnHealthDamaged += ShowDamage;

    private void OnDisable() => health.OnHealthDamaged -= ShowDamage;

    private void ShowDamage(EnemyHealth.DamageResult hit)
    {
        TMP_FontAsset displayFont = font != null ? font : TMP_Settings.GetFontAsset();
        if (displayFont == null)
        {
            if (!warnedAboutFont)
                Debug.LogWarning("Enemy Damage Popup needs a TMP font or a default TMP font asset.", this);
            warnedAboutFont = true;
            return;
        }

        if (hit.IsCritical)
        {
            Vector3 aboveEnemy = healthBar != null ? healthBar.BarCenter + Vector3.up * 0.25f
                : transform.position + Vector3.up * 2.45f;
            var popup = DamageNumberVisual.Create();
            popup.Show(hit.Amount, displayFont, criticalColor, criticalSize, criticalDuration,
                aboveEnemy, criticalRise, null, true);
            return;
        }

        Camera camera = Camera.main;
        Vector3 right = camera != null ? camera.transform.right : Vector3.right;
        Vector3 besideBar = healthBar != null ? healthBar.DamageAnchor(right)
            : transform.position + Vector3.up * 2.2f + right * 0.53f;
        if (latestNormal == null) latestNormal = DamageNumberVisual.Create();
        latestNormal.Show(hit.Amount, displayFont, normalColor, normalSize, normalDuration,
            besideBar, 0f, healthBar, false);
    }
}
