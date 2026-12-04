using UnityEngine;

[RequireComponent(typeof(BoxCollider2D))]
public class ExitGate : MonoBehaviour
{
    [SerializeField] private GameSession session;
    private void OnTriggerEnter2D(Collider2D other)
    {
        RubyController ruby = other.GetComponentInParent<RubyController>();
        if (ruby != null && session != null) session.TryFinish(ruby);
    }
}
