using UnityEngine;

[DisallowMultipleComponent]
public sealed class PlayerStamina : MonoBehaviour
{
    [SerializeField, Min(1f)] private float maxStamina = 100f;
    [SerializeField] private bool startFull = true;
    [SerializeField, Min(0f)] private float currentStamina = 100f;

    [Header("Recovery")]
    [SerializeField, Min(0f)] private float recoveryDelay = 0.7f;
    [SerializeField, Min(0f)] private float recoveryPerSecond = 26f;

    [Header("Action costs")]
    [SerializeField, Min(0f)] private float slashCost;
    [SerializeField, Min(0f)] private float runAttackCost;
    [SerializeField, Min(0f)] private float heavyAttackCost = 32f;
    [SerializeField, Min(0f)] private float rollCost = 22f;
    [SerializeField, Min(0f)] private float jumpCost = 12f;
    [SerializeField, Min(0f)] private float blockCost = 18f;

    private float delay;
    public float Maximum => maxStamina;
    public float Current => currentStamina;
    public float Fraction => currentStamina / maxStamina;
    internal bool CanRoll => currentStamina >= rollCost;

    private void Awake()
    {
        if (startFull)
            currentStamina = maxStamina;
    }

    private void OnValidate() => currentStamina = Mathf.Clamp(currentStamina, 0f, maxStamina);

    internal bool TryAttack(PlayerAttacks.Attack attack) => Spend(attack switch
    {
        PlayerAttacks.Attack.Force => heavyAttackCost,
        PlayerAttacks.Attack.Run => runAttackCost,
        PlayerAttacks.Attack.None => 0f,
        _ => slashCost
    });

    internal bool TryJump() => Spend(jumpCost);
    internal bool TryRoll() => Spend(rollCost);

    internal void RestoreFull()
    {
        currentStamina = maxStamina;
        delay = 0f;
    }

    internal bool TryBlock()
    {
        bool blocked = currentStamina >= blockCost;
        Spend(Mathf.Min(currentStamina, blockCost));
        return blocked;
    }

    private bool Spend(float cost)
    {
        if (cost <= 0f)
            return true;
        if (currentStamina < cost)
            return false;

        currentStamina -= cost;
        delay = recoveryDelay;
        return true;
    }

    internal void Tick(float deltaTime, bool canRecover)
    {
        if (!canRecover)
        {
            delay = recoveryDelay;
            return;
        }

        float recoveryTime = Mathf.Max(0f, deltaTime - delay);
        delay = Mathf.Max(0f, delay - deltaTime);
        currentStamina = Mathf.Min(maxStamina, currentStamina + recoveryPerSecond * recoveryTime);
    }
}
