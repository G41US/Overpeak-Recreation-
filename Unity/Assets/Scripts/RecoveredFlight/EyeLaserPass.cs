using UnityEngine;

// Camera and combat intent update first; recovered rig pose (100) and camera
// effects (200) finish before sampling animated pupils and drawing eye beams.
[DefaultExecutionOrder(300)]
public sealed class EyeLaserPass : MonoBehaviour
{
    PeakPlayer player;
    void Awake()=>player=GetComponent<PeakPlayer>();
    void LateUpdate(){if(player&&Time.deltaTime>0)player.RenderEyeBeams();}
}
