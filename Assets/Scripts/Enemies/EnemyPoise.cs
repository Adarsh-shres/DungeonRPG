using UnityEngine;

[DisallowMultipleComponent, RequireComponent(typeof(EnemyHealth))]
public sealed class EnemyPoise : MonoBehaviour
{
    [SerializeField, Min(1)] float capacity = 100;
    [SerializeField, Min(1)] float pressurePerHit = 35;
    [SerializeField, Min(1)] float pressurePerParry = 80;
    [SerializeField, Min(0)] float recoveryDelay = 1.6f;
    [SerializeField, Min(0)] float recoveryRate = 26;
    [SerializeField, Min(.1f)] float staggerDuration = 1.8f;
    [SerializeField] Transform model;

    EnemyHealth health;
    Quaternion rest;
    WardenAttackAnimation warden;
    float pressure, delay, remaining, lean;
    public bool Broken => remaining > 0;
    public float Fill => Broken ? remaining / staggerDuration : Mathf.Clamp01(pressure / capacity);

    void Awake()
    {
        health = GetComponent<EnemyHealth>();
        warden = GetComponent<WardenAttackAnimation>();
        if (model) rest = model.localRotation;
    }

    void OnEnable() => health.OnHealthDamaged += Hit;

    void OnDisable()
    {
        health.OnHealthDamaged -= Hit;
        pressure = delay = remaining = lean = 0;
        if (model) model.localRotation = rest;
    }

    void Hit(EnemyHealth.DamageResult hit)
    {
        AddPressure(pressurePerHit * (hit.IsCritical ? 1.5f : 1));
    }

    public void ApplyParryPressure() => AddPressure(pressurePerParry);

    private void AddPressure(float amount)
    {
        if (Broken || health.CurrentHealth <= 0) return;
        delay = recoveryDelay;
        pressure += amount;
        if (pressure >= capacity)
        {
            remaining = staggerDuration;
            pressure = 0;
        }
    }

    void Update() => Tick(Time.deltaTime);

    void Tick(float dt)
    {
        if (Broken) remaining = Mathf.Max(0, remaining - dt);
        else if (delay > 0) delay -= dt;
        else
        {
            float vitality = (float)health.CurrentHealth / health.MaxHealth;
            pressure = Mathf.Max(0, pressure - recoveryRate * Mathf.Lerp(.35f, 1, vitality) * dt);
        }
        // A full-body stagger replaces the old rigid model tilt on the Warden.
        if (!model || (warden && warden.isActiveAndEnabled)) return;
        lean = Mathf.MoveTowards(lean, Broken ? 1 : 0, dt * 6);
        model.localRotation = Quaternion.Euler(lean * 14, 0, lean * -4) * rest;
    }
}
