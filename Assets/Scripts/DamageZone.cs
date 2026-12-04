using UnityEngine;

[RequireComponent(typeof(BoxCollider2D))]
public class DamageZone : MonoBehaviour
{
    [Min(1)] public int damage = 1;
    private void OnTriggerEnter2D(Collider2D other) { ApplyDamage(other); }
    private void OnTriggerStay2D(Collider2D other) { ApplyDamage(other); }
    private void ApplyDamage(Collider2D other)
    {
        RubyController ruby = other.GetComponentInParent<RubyController>();
        if (ruby != null) ruby.ChangeHealth(-Mathf.Max(1, damage));
    }
}
