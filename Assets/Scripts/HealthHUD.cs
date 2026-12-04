using UnityEngine;
using UnityEngine.UI;

public class HealthHUD : MonoBehaviour
{
    [SerializeField] private RubyController ruby;
    [SerializeField] private Image fill;
    [SerializeField] private Text valueText;
    private void LateUpdate()
    {
        if (ruby == null) return;
        if (fill != null) fill.fillAmount = (float)ruby.health / Mathf.Max(1, ruby.maxHealth);
        if (valueText != null) valueText.text = $"{ruby.health}/{ruby.maxHealth}";
    }
}
