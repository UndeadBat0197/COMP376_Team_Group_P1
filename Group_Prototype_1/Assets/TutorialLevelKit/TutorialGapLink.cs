using UnityEngine;
// The first platform is fixed in world space, the second rotates with the tree.
// Disabling this gap also disables its separately-parented rotating disc.
public sealed class TutorialGapLink : MonoBehaviour
{
    public GameObject rotating;
    void OnEnable(){if(rotating)rotating.SetActive(true);}
    void OnDisable(){if(rotating)rotating.SetActive(false);}
}
