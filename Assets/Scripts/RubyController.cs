using UnityEngine;

[RequireComponent(typeof(Rigidbody2D))]
public class RubyController : MonoBehaviour
{
    [Min(0.1f)] public float speed = 3f;
    [Min(1)] public int maxHealth = 5;
    [Min(0f)] public float timeInvincible = 2f;
    public int health { get; private set; }

    [Header("Optional: assign only after setting up animation/audio")]
    [SerializeField] private Animator animator;
    [SerializeField] private AudioSource sfx;
    [SerializeField] private AudioClip playerHit;
    [SerializeField] private AudioClip collectSound;

    private Rigidbody2D body;
    private Vector2 moveInput;
    private Vector2 look = Vector2.down;
    private float damageCooldown;
    private GameSession session;
    private bool frozen;
    private bool animationReady;
    public bool CanPlay { get { return !frozen && (session == null || !session.ended); } }

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        maxHealth = Mathf.Max(1, maxHealth);
        health = maxHealth;
        body.gravityScale = 0f;
        body.freezeRotation = true;
        body.sleepMode = RigidbodySleepMode2D.NeverSleep;
        animationReady = animator != null && animator.runtimeAnimatorController != null;
        if (animationReady && (!HasParameter("Look X", AnimatorControllerParameterType.Float) ||
            !HasParameter("Look Y", AnimatorControllerParameterType.Float) ||
            !HasParameter("Speed", AnimatorControllerParameterType.Float) ||
            !HasParameter("Hit", AnimatorControllerParameterType.Trigger)))
        {
            animationReady = false;
            Debug.LogWarning("Ruby Animator parameters do not match the guide.", this);
        }
    }

    private bool HasParameter(string parameter, AnimatorControllerParameterType type)
    {
        foreach (AnimatorControllerParameter p in animator.parameters)
            if (p.name == parameter && p.type == type) return true;
        return false;
    }

    private void Update()
    {
        damageCooldown = Mathf.Max(0f, damageCooldown - Time.deltaTime);
        moveInput = CanPlay ? Vector2.ClampMagnitude(new Vector2(
            Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical")), 1f) : Vector2.zero;
        if (moveInput.sqrMagnitude > 0.001f) look = moveInput.normalized;
        if (animationReady)
        {
            animator.SetFloat("Look X", look.x);
            animator.SetFloat("Look Y", look.y);
            animator.SetFloat("Speed", moveInput.magnitude);
        }
    }

    private void FixedUpdate()
    {
        if (CanPlay) body.MovePosition(body.position + moveInput * Mathf.Max(0.1f, speed) * Time.fixedDeltaTime);
    }

    // Returns true only if HP actually changes. Other scripts never write health.
    public bool ChangeHealth(int amount)
    {
        if (!CanPlay || (amount < 0 && damageCooldown > 0f)) return false;
        int nextHealth = Mathf.Clamp(health + amount, 0, maxHealth);
        if (nextHealth == health) return false;
        health = nextHealth;
        if (amount < 0)
        {
            damageCooldown = Mathf.Max(0f, timeInvincible);
            if (animationReady) animator.SetTrigger("Hit");
            PlaySound(playerHit);
        }
        else PlaySound(collectSound);
        Debug.Log($"Ruby HP: {health}/{maxHealth}", this);
        if (health == 0 && session != null) session.NotifyPlayerDefeated(this);
        return true;
    }

    public void PlayPickupSound() { PlaySound(collectSound); }
    private void PlaySound(AudioClip clip)
    {
        if (sfx != null && clip != null) sfx.PlayOneShot(clip);
    }

    // GameSession binds itself; no second reference to assign in Inspector.
    internal bool BindSession(GameSession owner)
    {
        if (session != null && session != owner) return false;
        session = owner;
        return true;
    }

    internal void FreezeForResult()
    {
        frozen = true;
        moveInput = Vector2.zero;
        if (body != null) body.constraints = RigidbodyConstraints2D.FreezeAll;
        if (animationReady) animator.SetFloat("Speed", 0f);
    }
}
