using UnityEngine;
[RequireComponent(typeof(BoxCollider))]
public sealed class ThornMazeExit : MonoBehaviour
{
    public ThornReconstruction manager;
    public int index;
    void OnTriggerEnter(Collider other) { TryExit(other); }
    void OnTriggerStay(Collider other) { TryExit(other); }
    void TryExit(Collider other)
    {
        if(manager!=null && other.GetComponentInParent<CharacterController>()==manager.player && manager.player!=null)
            manager.TryFinish(index);
    }
}
