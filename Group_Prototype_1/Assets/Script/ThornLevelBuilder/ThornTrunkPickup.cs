using UnityEngine;

// Scene-specific pickup; does not alter Fruit.cs or the shared goal prefab.
public sealed class ThornTrunkPickup : MonoBehaviour
{
    public int index;
    public ThornReconstruction manager;
    void OnTriggerEnter(Collider other) { TryPickup(other); }
    void OnTriggerStay(Collider other) { TryPickup(other); }
    void TryPickup(Collider other)
    {
        var controller=other.GetComponentInParent<CharacterController>();
        if(manager!=null && controller!=null && controller==manager.player)
            manager.Collect(this);
    }
}
