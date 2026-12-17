using UnityEngine;
using UnityEngine.UI;

namespace OverPeakRecreation.NPC
{
    public sealed class DialogueUI : MonoBehaviour
    {
        [SerializeField] private GameObject panel;
        [SerializeField] private Text speakerLabel;
        [SerializeField] private Text dialogueLabel;
        [SerializeField] private Button nextButton;
        private DialogueSequence activeSequence;
        private int lineIndex;

        private void Awake()
        {
            if (panel != null) panel.SetActive(false);
            if (nextButton != null) nextButton.onClick.AddListener(Advance);
        }

        public void Open(DialogueSequence sequence)
        {
            if (sequence == null || sequence.Lines == null || sequence.Lines.Length == 0) return;
            activeSequence = sequence;
            lineIndex = 0;
            if (panel != null) panel.SetActive(true);
            RenderLine();
        }

        public void Advance()
        {
            if (activeSequence == null) return;
            lineIndex++;
            if (lineIndex >= activeSequence.Lines.Length)
            {
                Close();
                return;
            }
            RenderLine();
        }

        public void Close()
        {
            activeSequence = null;
            if (panel != null) panel.SetActive(false);
        }

        private void RenderLine()
        {
            if (speakerLabel != null) speakerLabel.text = activeSequence.SpeakerName;
            if (dialogueLabel != null) dialogueLabel.text = activeSequence.Lines[lineIndex];
            if (nextButton != null)
            {
                var label = nextButton.GetComponentInChildren<Text>();
                if (label != null) label.text = lineIndex == activeSequence.Lines.Length - 1 ? "CLOSE" : "NEXT";
            }
        }
    }
}