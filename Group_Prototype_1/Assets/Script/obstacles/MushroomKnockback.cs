using System.Collections;
using UnityEngine;

public class MushroomKnockback : MonoBehaviour
{
    [Header("Knockback Settings")]
    [Tooltip("Horizontal push speed in units/sec.")]
    public float knockbackForce = 16f;

    [Tooltip("Upward bounce speed in units/sec.")]
    public float upwardForce = 8f;

    [Tooltip("How long the push lasts in seconds.")]
    public float pushDuration = 0.25f;

    [Tooltip("Prevents re-triggering on the same player immediately.")]
    public float cooldown = 0.3f;

    [Header("Knockback Audio")]
    public AudioClip knockbackSound;

    [Range(0f, 1f)]
    public float soundVolume = 0.7f;

    private AudioSource knockbackAudio;

    private float lastTriggerTime = -10f;

    private void Awake()
    {
        knockbackAudio = gameObject.AddComponent<AudioSource>();

        knockbackAudio.playOnAwake = false;
        knockbackAudio.loop = false;
        knockbackAudio.spatialBlend = 1f;
        knockbackAudio.dopplerLevel = 0f;
        knockbackAudio.rolloffMode = AudioRolloffMode.Linear;
        knockbackAudio.minDistance = 3f;
        knockbackAudio.maxDistance = 30f;
    }

    private void PlayKnockbackSound()
    {
        if (knockbackAudio != null && knockbackSound != null)
        {
            knockbackAudio.Stop();

            knockbackAudio.PlayOneShot(
                knockbackSound,
                soundVolume
            );
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!other.CompareTag("Player")) return;
        if (Time.time - lastTriggerTime < cooldown) return;

        CharacterController controller =
            other.GetComponentInParent<CharacterController>();

        if (controller == null) return;

        lastTriggerTime = Time.time;

        // Calculate horizontal direction away from the object.
        Vector3 direction =
            controller.transform.position - transform.position;

        direction.y = 0f;

        if (direction.sqrMagnitude < 0.001f)
            direction = -controller.transform.forward;
        else
            direction.Normalize();

        // Play sound when the player is launched.
        PlayKnockbackSound();

        StartCoroutine(
            PushController(controller, direction)
        );
    }

    private IEnumerator PushController(
        CharacterController controller,
        Vector3 horizontalDir)
    {
        float elapsed = 0f;
        float currentUpward = upwardForce;

        while (elapsed < pushDuration)
        {
            if (controller == null) yield break;

            float dt = Time.deltaTime;
            elapsed += dt;

            float progress = elapsed / pushDuration;

            float currentHorizontal = Mathf.Lerp(
                knockbackForce,
                0f,
                progress
            );

            currentUpward += Physics.gravity.y * dt;

            Vector3 velocity =
                horizontalDir * currentHorizontal +
                Vector3.up * currentUpward;

            controller.Move(velocity * dt);

            yield return null;
        }
    }
}