using UnityEngine;

namespace ProceduralLab.Common
{
    // Attach to a root GameObject in each scene to display basic info in Play mode.
    public class SceneBootstrap : MonoBehaviour
    {
        [SerializeField] private string sceneName       = "Scene";
        [SerializeField] private string phaseDescription = "Phase description";
        [SerializeField] private bool   showOverlay      = true;

        private GUIStyle _labelStyle;

        private void Awake()
        {
            Debug.Log($"[ProceduralLab] {sceneName}: {phaseDescription}");
        }

        private void OnGUI()
        {
            if (!showOverlay) return;

            if (_labelStyle == null)
            {
                _labelStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize  = 14,
                    fontStyle = FontStyle.Bold
                };
                _labelStyle.normal.textColor = Color.white;
            }

            GUI.Label(new Rect(10, 10, 500, 24), $"Procedural Lab | {sceneName}", _labelStyle);
            GUI.Label(new Rect(10, 30, 500, 24), phaseDescription);
        }
    }
}
