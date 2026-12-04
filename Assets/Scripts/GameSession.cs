using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

public class GameSession : MonoBehaviour
{
    [SerializeField] private RubyController ruby;
    [Min(1)] [SerializeField] private int requiredGears = 3;
    [SerializeField] private Text gearText;
    [SerializeField] private GameObject resultPanel;
    [SerializeField] private Text resultText;
    [SerializeField] private Text statusText;
    [SerializeField] private AudioSource sfx;
    [SerializeField] private AudioClip questComplete;
    public int gears { get; private set; }
    public bool ended { get; private set; }
    private bool ready;
    private bool restarting;

    private void Awake()
    {
        requiredGears = Mathf.Max(1, requiredGears);
        if (ruby == null || !ruby.BindSession(this))
        {
            Debug.LogError("GameSession requires one assigned Ruby; do not duplicate the session.", this);
            enabled = false;
            return;
        }
        ready = true;
        if (resultPanel != null) resultPanel.SetActive(false);
        RefreshGearText();
        SetStatus("Collect all gears, then reach the exit.");
    }

    private void Update()
    {
        if (!ready) return;
        if (!ended && ruby.health <= 0) Finish(false);
        if (Input.GetKeyDown(KeyCode.R)) Restart();
    }

    public bool AddGear(RubyController player)
    {
        if (!ready || ended || player != ruby || ruby.health <= 0 || gears >= requiredGears) return false;
        gears++;
        RefreshGearText();
        ruby.PlayPickupSound();
        SetStatus(gears >= requiredGears ? "All gears found! Reach the exit." : "Gear collected!");
        return true;
    }

    public void TryFinish(RubyController player)
    {
        if (!ready || ended || player != ruby) return;
        if (ruby.health <= 0) { Finish(false); return; }
        if (gears < requiredGears) { SetStatus($"Need {requiredGears - gears} more gear(s)."); return; }
        Finish(true);
    }

    internal void NotifyPlayerDefeated(RubyController player)
    {
        if (ready && player == ruby && ruby.health <= 0) Finish(false);
    }

    private void Finish(bool won)
    {
        if (ended) return;
        ended = true;
        ruby.FreezeForResult();
        if (resultText != null) resultText.text = won ? "MISSION COMPLETE!\nPress R to restart" : "GAME OVER\nPress R to restart";
        if (resultPanel != null) resultPanel.SetActive(true);
        SetStatus(won ? "Mission complete!" : "Game over.");
        if (won && sfx != null && questComplete != null) sfx.PlayOneShot(questComplete);
        Debug.Log(won ? "Mission complete!" : "Game over.", this);
    }

    public void Restart()
    {
        if (!ready || restarting) return;
        int index = SceneManager.GetActiveScene().buildIndex;
        if (index < 0) { Debug.LogError("Add MainScene to Build Settings before restarting.", this); return; }
        restarting = true;
        SceneManager.LoadScene(index);
    }
    private void RefreshGearText() { if (gearText != null) gearText.text = $"Gears: {gears}/{requiredGears}"; }
    private void SetStatus(string message)
    {
        if (statusText != null) statusText.text = message;
        else Debug.Log(message, this);
    }
}
