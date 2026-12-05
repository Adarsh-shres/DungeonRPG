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
    {
        if (amount <= 0 || CurrentHealth == 0) return;
        int previousHealth = CurrentHealth;
        CurrentHealth = Mathf.Max(0, CurrentHealth - amount);
        int actualDamage = previousHealth - CurrentHealth;
        OnHealthDamaged?.Invoke(new DamageResult(actualDamage, isCritical));
        if (CurrentHealth == 0) gameObject.SetActive(false);
    }

    public readonly struct DamageResult
    {
        public int Amount { get; }
        public bool IsCritical { get; }

        public DamageResult(int amount, bool isCritical)
        {
            Amount = amount;
            IsCritical = isCritical;
        }
    }
}
