using UnityEngine;

namespace OverPeakRecreation.NPC
{
    [CreateAssetMenu(fileName = "Dialogue", menuName = "OverPeak/NPC/Dialogue Sequence")]
    public sealed class DialogueSequence : ScriptableObject
    {
        [SerializeField] private string speakerName;
        [TextArea(2, 5)] [SerializeField] private string[] lines;
        public string SpeakerName => speakerName;
        public string[] Lines => lines;
    }
}