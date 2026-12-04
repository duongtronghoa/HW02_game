using UnityEngine;

[RequireComponent(typeof(BoxCollider2D))]
public class GearCollectible : MonoBehaviour
{
    [SerializeField] private GameSession session;
    private bool collected;
    private void OnTriggerEnter2D(Collider2D other)
    {
        if (collected || session == null) return;
        RubyController ruby = other.GetComponentInParent<RubyController>();
        if (ruby == null || !session.AddGear(ruby)) return;
        collected = true;
        Destroy(gameObject);
    }
}
