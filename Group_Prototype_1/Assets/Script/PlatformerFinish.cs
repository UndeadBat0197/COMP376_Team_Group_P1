using UnityEngine;

[RequireComponent(typeof(Collider))]
public class PlatformerFinish : MonoBehaviour
{
    private void OnTriggerEnter(Collider other)
    {
        CharacterController player =
            other.GetComponentInParent<CharacterController>();

        if (player == null || !player.CompareTag("Player"))
            return;

        if (GameManager.Instance != null)
            GameManager.Instance.ReachGoal();
    }
}
