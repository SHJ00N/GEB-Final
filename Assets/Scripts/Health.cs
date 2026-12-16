using UnityEngine;

[DisallowMultipleComponent]
public sealed class Health : MonoBehaviour
{
    [SerializeField, Min(1)] private int maxHealth = 100;
    [SerializeField, Tooltip("최대 체력으로 시작합니다. 해제하면 Current Health 값으로 시작합니다.")]
    private bool startFull = true;
    [SerializeField, Min(0)] private int currentHealth = 100;

    public int Maximum => maxHealth;
    public int Current => currentHealth;
    public bool IsDead => currentHealth == 0;
    public float Fraction => (float)currentHealth / maxHealth;
    public event System.Action Died;

    private void Awake()
    {
        currentHealth = startFull ? maxHealth : Mathf.Clamp(currentHealth, 0, maxHealth);
    }

    private void OnValidate()
    {
        currentHealth = Mathf.Clamp(currentHealth, 0, maxHealth);
    }

    internal void ResetForReuse() => currentHealth = maxHealth;

    public void TakeDamage(int amount)
    {
        if (amount <= 0 || IsDead)
            return;

        currentHealth = Mathf.Max(0, currentHealth - amount);
        if (IsDead)
            Died?.Invoke();
    }

    public void Heal(int amount)
    {
        if (amount > 0 && !IsDead)
            currentHealth += Mathf.Min(amount, maxHealth - currentHealth);
    }
}
