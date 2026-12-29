using UnityEngine;

[DisallowMultipleComponent]
public sealed class EnemyHealth : MonoBehaviour
{
    [SerializeField, Min(1)] private int maxHealth = 100;

    public int MaxHealth => maxHealth;
    public int CurrentHealth { get; private set; }

    public event System.Action<DamageResult> OnHealthDamaged;

    private void Awake() => CurrentHealth = maxHealth;

    public void TakeDamage(int amount) => TakeDamage(amount, isCritical: false);

    public void TakeDamage(int amount, bool isCritical)
        => ApplyDamage(amount, isCritical, null);

    public void TakeDamageAt(int amount, Vector3 point, Vector3 normal)
        => ApplyDamage(amount, false, (point, normal));

    private void ApplyDamage(int amount, bool isCritical, (Vector3 point, Vector3 normal)? impact)
    {
        if (amount <= 0 || CurrentHealth == 0) return;
        int previousHealth = CurrentHealth;
        CurrentHealth = Mathf.Max(0, CurrentHealth - amount);
        int actualDamage = previousHealth - CurrentHealth;
        OnHealthDamaged?.Invoke(new DamageResult(actualDamage, isCritical, impact?.point));
        if (impact is { } contact) EnemyHitCue.Play(contact.point, contact.normal);
        if (CurrentHealth == 0) gameObject.SetActive(false);
    }

    public readonly struct DamageResult
    {
        public int Amount { get; }
        public bool IsCritical { get; }

        public Vector3? Point { get; }

        public DamageResult(int amount, bool isCritical, Vector3? point = null)
        {
            Amount = amount;
            IsCritical = isCritical;
            Point = point;
        }
    }
}
