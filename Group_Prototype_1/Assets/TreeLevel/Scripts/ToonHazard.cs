
using UnityEngine;

[RequireComponent(typeof(Collider))]
public class ToonHazard : MonoBehaviour
{
    public float damage = 1f;

    [Header("Thorn Hit Audio")]
    public AudioClip hitSound;

    [Range(0f, 1f)]
    public float hitVolume = 0.8f;

    void Awake()
    {
        GetComponent<Collider>().isTrigger = true;
    }

    void OnTriggerEnter(Collider other)
    {
        Hurt(other);
    }

    void OnTriggerStay(Collider other)
    {
        Hurt(other);
    }

    void Hurt(Collider other)
    {
        PlayerHealth health =
            other.GetComponentInParent<PlayerHealth>();

        if (health == null)
            return;

        Vector3 hitPosition = health.transform.position;

        if (health.TakeDamage(damage))
        {
            if (hitSound != null)
            {
                AudioSource.PlayClipAtPoint(
                    hitSound,
                    hitPosition,
                    hitVolume
                );
            }
        }
    }
}
