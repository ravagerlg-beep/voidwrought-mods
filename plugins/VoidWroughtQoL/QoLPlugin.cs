using System;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.Mono;
using UnityEngine;
using Utility;
using VoidwroughtCore;

namespace VoidWroughtQoL
{
    [BepInPlugin("dev.local.voidwrought.qol", "VoidWrought QoL", "1.0.0")]
    public class QoLPlugin : BaseUnityPlugin
    {
        private ManualLogSource _log;
        private bool _panelVisible;
        private Rect _window = new Rect(30, 80, 320, 380);
        private string _status = "";

        private bool _showFps;
        private float _fpsTimer;
        private int _fps;

        private bool _vsyncOff;
        private bool _fovEnabled;
        private float _fov = 60f;
        private float _defaultFov = 60f;
        private bool _timescaleEnabled;
        private float _timescale = 1f;
        private bool _cursorCaptured;
        private bool _savedCursorVisible;
        private CursorLockMode _savedCursorLock;

        private void Awake()
        {
            _log = Logger;
            _log.LogInfo("VoidWrought QoL loaded. Press F2 in-game.");
            DontDestroyOnLoad(gameObject);
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.F2))
            {
                _panelVisible = !_panelVisible;
                _log.LogInfo($"QoL panel: {(_panelVisible ? "shown" : "hidden")}");
                if (_panelVisible) CaptureCursor(); else RestoreCursor();
            }

            if (_showFps)
            {
                _fpsTimer += Time.unscaledDeltaTime;
                if (_fpsTimer >= 0.5f)
                {
                    _fps = (int)(1f / Mathf.Max(Time.unscaledDeltaTime, 0.0001f));
                    _fpsTimer = 0f;
                }
            }

            if (_timescaleEnabled)
                Time.timeScale = _timescale;

            if (_fovEnabled)
            {
                var cam = SafeCamera();
                if (cam != null)
                    cam.fieldOfView = _fov;
            }
        }

        private void OnGUI()
        {
            if (_showFps)
            {
                var style = new GUIStyle(GUI.skin.label) { fontSize = 16, normal = { textColor = Color.yellow } };
                GUI.Label(new Rect(Screen.width - 110, 10, 100, 24), $"{_fps} FPS", style);
            }

            if (_panelVisible && GameReady())
            {
                Cursor.visible = true;
                Cursor.lockState = CursorLockMode.None;
                _window = GUI.Window(0x516F6C, _window, DrawWindow, "VoidWrought QoL");
            }
        }

        private static bool GameReady()
        {
            try
            {
                return Core.Player != null
                    && Core.Player.Player != null
                    && Core.Player.Inventory != null
                    && Core.Player.Inventory.Initialized;
            }
            catch
            {
                return false;
            }
        }

        private void Status(string msg)
        {
            _status = msg;
            _log.LogInfo(msg);
        }

        private void DrawWindow(int id)
        {
            GUILayout.BeginVertical();

            GUILayout.Label("Display", GUI.skin.box);
            _showFps = GUILayout.Toggle(_showFps, " FPS counter");

            var vsync = GUILayout.Toggle(_vsyncOff, " VSync OFF");
            if (vsync != _vsyncOff)
            {
                _vsyncOff = vsync;
                QualitySettings.vSyncCount = vsync ? 0 : 1;
                Status($"VSync {(vsync ? "OFF" : "ON")}");
            }

            GUILayout.Space(6);
            GUILayout.Label("Camera", GUI.skin.box);
            _fovEnabled = GUILayout.Toggle(_fovEnabled, " Custom FOV");
            if (_fovEnabled)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("FOV", GUILayout.Width(30));
                _fov = GUILayout.HorizontalSlider(_fov, 30f, 140f);
                GUILayout.Label(((int)_fov).ToString(), GUILayout.Width(30));
                GUILayout.EndHorizontal();
            }
            else if (GUILayout.Button("Reset FOV"))
            {
                var cam = SafeCamera();
                if (cam != null) cam.fieldOfView = _defaultFov;
                _fov = _defaultFov;
            }

            GUILayout.Space(6);
            GUILayout.Label("Time", GUI.skin.box);
            _timescaleEnabled = GUILayout.Toggle(_timescaleEnabled, " Slow / fast motion");
            if (_timescaleEnabled)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("x" + _timescale.ToString("0.00"), GUILayout.Width(50));
                _timescale = GUILayout.HorizontalSlider(_timescale, 0.1f, 3f);
                Time.timeScale = _timescale;
                GUILayout.EndHorizontal();
            }
            else if (GUILayout.Button("Reset time scale"))
            {
                _timescale = 1f;
                Time.timeScale = 1f;
                Status("Time scale reset");
            }

            GUILayout.Space(6);
            GUILayout.Label("Teleport", GUI.skin.box);
            if (GUILayout.Button("Teleport to Shrine"))
                TeleportToShrine();
            if (GUILayout.Button("Teleport to Checkpoint"))
                TeleportToCheckpoint();

            GUILayout.Space(4);
            if (!string.IsNullOrEmpty(_status))
                GUILayout.Label(_status);

            GUILayout.EndVertical();
            GUI.DragWindow(new Rect(0, 0, 10000, 20));
        }

        private void CaptureCursor()
        {
            if (!_cursorCaptured)
            {
                _savedCursorVisible = Cursor.visible;
                _savedCursorLock = Cursor.lockState;
                _cursorCaptured = true;
            }
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
        }

        private void RestoreCursor()
        {
            if (_cursorCaptured)
            {
                Cursor.visible = _savedCursorVisible;
                Cursor.lockState = _savedCursorLock;
                _cursorCaptured = false;
            }
        }

        private Camera SafeCamera()
        {
            try
            {
                return Core.Utility?.Camera?.MainCamera;
            }
            catch
            {
                return null;
            }
        }

        private void TeleportToShrine()
        {
            try
            {
                if (!Core.SaveLoad.SaveDataCreated)
                {
                    Status("No save data — enter a save first");
                    return;
                }
                var settings = Core.Game.Settings;
                SceneLoader.Load(settings.SaveRoomTeleportTargetScene, settings.SaveRoomTeleportTargetPos,
                    settings.ScreenFadeTime);
                Status("Teleporting to Shrine...");
            }
            catch (Exception e)
            {
                _log.LogError($"TeleportToShrine failed: {e}");
                Status("Teleport failed (see log)");
            }
        }

        private void TeleportToCheckpoint()
        {
            try
            {
                var stats = Core.Player.Player.Stats;
                if (string.IsNullOrEmpty(stats.SceneHoldingCheckpoint))
                {
                    Status("No checkpoint set");
                    return;
                }
                SceneLoader.Load(stats.SceneHoldingCheckpoint, stats.Checkpoint, 0f, skipFade: true);
                Status($"Teleporting to checkpoint ({stats.SceneHoldingCheckpoint})...");
            }
            catch (Exception e)
            {
                _log.LogError($"TeleportToCheckpoint failed: {e}");
                Status("Teleport failed (see log)");
            }
        }
    }
}
