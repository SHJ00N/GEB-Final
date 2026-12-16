using UnityEngine;

[DisallowMultipleComponent]
public sealed class PlayerVitalsHUD : MonoBehaviour
{
    [SerializeField] private Health health;
    [SerializeField] private PlayerStamina stamina;
    [SerializeField] private UnityEngine.UI.Image healthFill;
    [SerializeField] private UnityEngine.UI.Image staminaFill;
    [SerializeField] private UnityEngine.UI.Image damageTrail;
    [SerializeField, Min(0f)] private float trailDelay = 0.38f;
    [SerializeField, Min(0.01f)] private float trailSpeed = 0.65f;

    private float trailStarts;

    private void OnEnable() => Refresh(true);

    private void LateUpdate() => Refresh(false);

    private void Refresh(bool reset)
    {
        if (health == null || stamina == null || healthFill == null || staminaFill == null || damageTrail == null)
            return;

        float value = health.Fraction;
        if (!reset && value < healthFill.fillAmount)
            trailStarts = Time.time + trailDelay;
        healthFill.fillAmount = value;
        staminaFill.fillAmount = stamina.Fraction;
        if (reset || value >= damageTrail.fillAmount)
            damageTrail.fillAmount = value;
        else if (Time.time >= trailStarts)
            damageTrail.fillAmount = Mathf.MoveTowards(damageTrail.fillAmount, value, trailSpeed * Time.deltaTime);
    }
}
