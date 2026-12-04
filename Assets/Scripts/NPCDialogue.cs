using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(CircleCollider2D))]
public class NPCDialogue : MonoBehaviour
{
    [SerializeField] private GameObject panel;
    [SerializeField] private GameSession session;
    private readonly HashSet<Collider2D> nearby = new HashSet<Collider2D>();
    private void Awake() { Close(); }
    private void OnTriggerEnter2D(Collider2D other)
    {
        if (other.GetComponentInParent<RubyController>() != null) nearby.Add(other);
    }
    private void OnTriggerExit2D(Collider2D other)
    {
        nearby.Remove(other);
        if (nearby.Count == 0) Close();
    }
    private void Update()
    {
        nearby.RemoveWhere(c => c == null || !c.enabled || !c.gameObject.activeInHierarchy);
        if (nearby.Count == 0 || (session != null && session.ended)) { Close(); return; }
        if (panel != null && Input.GetKeyDown(KeyCode.E)) panel.SetActive(!panel.activeSelf);
    }
    private void OnDisable() { nearby.Clear(); Close(); }
    private void Close() { if (panel != null) panel.SetActive(false); }
}
