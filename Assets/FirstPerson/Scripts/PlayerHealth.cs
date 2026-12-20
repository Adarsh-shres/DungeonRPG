using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class PlayerHealth : MonoBehaviour
{
    [SerializeField, Min(1)] private int maxHealth = 100;
    [SerializeField] private Image healthFill;

    public int CurrentHealth { get; private set; }

    private void Awake() => SetHealth(maxHealth);

    public void TakeDamage(int damage)
    {
        if (damage > 0) SetHealth(Mathf.Max(0, CurrentHealth - damage));
    }

    private void SetHealth(int value)
    {
        CurrentHealth = value;
        if (healthFill) healthFill.fillAmount = (float)value / maxHealth;
    }
}
