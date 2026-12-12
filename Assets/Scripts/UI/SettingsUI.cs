using UnityEngine;
using UnityEngine.EventSystems;

namespace OverPeak.UI
{
    // Opens or closes the settings panel.
    public sealed class SettingsToggle : MonoBehaviour, IPointerClickHandler
    {
        [SerializeField] private GameObject panel;

        public void OnPointerClick(PointerEventData eventData) => panel.SetActive(!panel.activeSelf);
    }

    // Opens the latest GitHub release, where the newer APK is downloaded and installed.
    public sealed class UpdateButton : MonoBehaviour, IPointerClickHandler
    {
        private const string LatestReleaseUrl = "https://github.com/G41US/Overpeak-Recreation-/releases/latest";

        public void OnPointerClick(PointerEventData eventData) => Application.OpenURL(LatestReleaseUrl);
    }
}
