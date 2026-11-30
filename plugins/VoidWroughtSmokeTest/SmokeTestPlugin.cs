using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.Mono;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace VoidWroughtSmokeTest
{
    [BepInPlugin("dev.local.voidwrought.smoketest", "VoidWrought Smoke Test", "1.0.0")]
    public class SmokeTestPlugin : BaseUnityPlugin
    {
        private ManualLogSource _log;
        private bool _showOverlay;

        private void Awake()
        {
            _log = Logger;
            _log.LogInfo("SmokeTest cargado. Pulsa F1 para mostrar el overlay.");
            DontDestroyOnLoad(gameObject);
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.F1))
            {
                _showOverlay = !_showOverlay;
                _log.LogInfo($"Overlay: {(_showOverlay ? "ON" : "OFF")}");
            }
        }

        private void OnGUI()
        {
            if (!_showOverlay)
                return;

            var style = new GUIStyle(GUI.skin.box)
            {
                alignment = TextAnchor.UpperLeft,
                fontSize = 18,
            };

            var scene = SceneManager.GetActiveScene().name;
            GUILayout.BeginArea(new Rect(10, 10, 520, 80), GUI.skin.box);
            GUILayout.Label("VoidWrought Smoke Test OK", style);
            GUILayout.Label($"Scene: {scene} | FPS: {1f / Mathf.Max(Time.unscaledDeltaTime, 0.0001f):F0}");
            GUILayout.Label("Pulsa F1 para ocultar");
            GUILayout.EndArea();
        }
    }
}
