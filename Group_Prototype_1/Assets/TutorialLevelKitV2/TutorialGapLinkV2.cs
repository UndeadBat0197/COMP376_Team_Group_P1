using UnityEngine;
// All rotating platforms in a gap share a parent. Toggle that group together with
// the fixed recovery platforms when the reconstruction sequence closes this gap.
public sealed class TutorialGapLinkV2 : MonoBehaviour
{
    public GameObject rotating;
    void OnEnable(){if(rotating)rotating.SetActive(true);}
    void OnDisable(){if(rotating)rotating.SetActive(false);}
}
