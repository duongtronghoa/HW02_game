using UnityEngine;

[RequireComponent(typeof(BoxCollider2D))]
public class HealthCollectible : MonoBehaviour
{
    [Min(1)] public int healAmount = 1;
    private bool collected;
    private void OnTriggerEnter2D(Collider2D other)
    {
        if (collected) return;
        RubyController ruby = other.GetComponentInParent<RubyController>();
        if (ruby == null || !ruby.ChangeHealth(Mathf.Max(1, healAmount))) return;
        collected = true;
        Destroy(gameObject);
    }
}
