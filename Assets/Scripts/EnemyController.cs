using UnityEngine;

[RequireComponent(typeof(Rigidbody2D), typeof(BoxCollider2D))]
public class EnemyController : MonoBehaviour
{
    [Min(0.1f)] public float speed = 1.5f;
    public bool vertical;
    [Min(0.1f)] public float changeTime = 3f;
    [Min(1)] public int damage = 1;
    [SerializeField] private Animator animator;
    private Rigidbody2D body;
    private Vector2 pointA, pointB;
    private float timer;
    private bool towardB = true;
    private bool animationReady;

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        body.gravityScale = 0f;
        body.freezeRotation = true;
        pointA = body.position;
        Vector2 axis = vertical ? Vector2.up : Vector2.right;
        pointB = pointA + axis * Mathf.Max(0.1f, speed) * Mathf.Max(0.1f, changeTime);
        timer = Mathf.Max(0.1f, changeTime);
        animationReady = animator != null && animator.runtimeAnimatorController != null;
        if (animationReady)
        {
            bool x = false, y = false;
            foreach (AnimatorControllerParameter p in animator.parameters)
            {
                if (p.type != AnimatorControllerParameterType.Float) continue;
                if (p.name == "Move X") x = true;
                if (p.name == "Move Y") y = true;
            }
            animationReady = x && y;
            if (!animationReady) Debug.LogWarning("Robot Animator needs Move X and Move Y.", this);
        }
    }

    private void FixedUpdate()
    {
        Vector2 target = towardB ? pointB : pointA;
        Vector2 next = Vector2.MoveTowards(body.position, target,
            Mathf.Max(0.1f, speed) * Time.fixedDeltaTime);
        body.MovePosition(next);
        if (animationReady)
        {
            float direction = towardB ? 1f : -1f;
            animator.SetFloat("Move X", vertical ? 0f : direction);
            animator.SetFloat("Move Y", vertical ? direction : 0f);
        }
        timer -= Time.fixedDeltaTime;
        if (timer <= 0.00001f)
        {
            towardB = !towardB;
            timer += Mathf.Max(0.1f, changeTime);
        }
    }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        RubyController ruby = collision.gameObject.GetComponentInParent<RubyController>();
        if (ruby != null) ruby.ChangeHealth(-Mathf.Max(1, damage));
    }
}
