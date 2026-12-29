using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class PlayerStamina : MonoBehaviour
{
    [SerializeField, Min(1f)] private float maxStamina = 100f;
    [SerializeField, Min(0f)] private float recoveryDelay = 1.25f;
    [SerializeField, Min(0f)] private float recoveryPerSecond = 20f;
    [SerializeField] private Image staminaFill;

    public float Current { get; private set; }
    public float Fraction => Current / maxStamina;
    private float recoverAt;
    private FirstPersonAttack combat;

    private void Awake()
    {
        combat = GetComponent<FirstPersonAttack>();
        SetStamina(maxStamina);
    }

    public bool TrySpend(float cost)
    {
        if (cost < 0f || Current < cost) return false;
        if (cost == 0f) return true;

        SetStamina(Current - cost);
        recoverAt = Time.time + recoveryDelay;
        return true;
    }

    private void Update()
    {
        if (Current >= maxStamina || Time.time < recoverAt) return;

        // Dropping guard between exchanges restores stamina much faster.
        float rate = combat && combat.Guarding ? recoveryPerSecond * .2f : recoveryPerSecond;
        SetStamina(Mathf.Min(maxStamina, Current + rate * Time.deltaTime));
    }

    private void SetStamina(float value)
    {
        Current = value;
        if (staminaFill != null) staminaFill.fillAmount = Fraction;
    }
}
