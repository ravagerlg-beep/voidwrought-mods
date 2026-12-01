using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.Mono;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace VoidWroughtModSettings
{
    [BepInPlugin("dev.local.voidwrought.modsettings", "VoidWrought Mod Settings", "1.0.0")]
    public class ModSettingsPlugin : BaseUnityPlugin
    {
        private const string QolGuid = "dev.local.voidwrought.qol";
        private const string ImpactGuid = "dev.local.voidwrought.impactframes";
        private const string RpgGuid = "dev.local.voidwrought.rpgscaling";

        private ManualLogSource _log;
        private bool _visible;
        private bool _cursorCaptured;
        private bool _savedCursorVisible;
        private CursorLockMode _savedCursorLock;
        private bool _built;

        private Canvas _canvas;
        private RectTransform _panel;
        private TextMeshProUGUI _rpgLabel;
        private readonly List<Action> _refreshers = new List<Action>();

        private object _qol;
        private Type _impactType;
        private Type _rpgType;

        private void Awake()
        {
            _log = Logger;
            _log.LogInfo("Mod Settings loaded. Press F4 for the mods panel.");
            DontDestroyOnLoad(gameObject);
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.F4))
            {
                _visible = !_visible;
                _log.LogInfo($"Mod settings panel: {(_visible ? "shown" : "hidden")}");
                if (_visible)
                {
                    EnsureEventSystem();
                    EnsurePanel();
                    CaptureCursor();
                }
                else
                {
                    RestoreCursor();
                }
            }

            if (_visible)
            {
                Cursor.visible = true;
                Cursor.lockState = CursorLockMode.None;
            }

            if (_visible && _rpgLabel != null)
                RefreshRpgLabel();
        }

        private void CaptureCursor()
        {
            if (!_cursorCaptured)
            {
                _savedCursorVisible = Cursor.visible;
                _savedCursorLock = Cursor.lockState;
                _cursorCaptured = true;
            }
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

        private void EnsureEventSystem()
        {
            if (EventSystem.current != null)
                return;
            var go = new GameObject("ModSettings_EventSystem");
            go.AddComponent<EventSystem>();
            go.AddComponent<StandaloneInputModule>();
        }

        private static Type FindPluginType(string guid)
        {
            try
            {
                foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    Type[] types;
                    try { types = asm.GetTypes(); }
                    catch { continue; }
                    foreach (var t in types)
                    {
                        var attrs = t.GetCustomAttributes(false);
                        foreach (var a in attrs)
                        {
                            var at = a.GetType();
                            if (at.Name != "BepInPlugin")
                                continue;
                            var g = at.GetProperty("GUID")?.GetValue(a) as string;
                            if (g == guid)
                                return t;
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        private static object FindPluginInstance(string guid)
        {
            var t = FindPluginType(guid);
            if (t == null)
                return null;
            try
            {
                var objs = UnityEngine.Object.FindObjectsOfType(t);
                return objs.Length > 0 ? objs[0] : null;
            }
            catch { }
            return null;
        }

        // ---------------- Panel construction ----------------

        private void EnsurePanel()
        {
            if (_built)
                return;
            _built = true;

            _qol = FindPluginInstance(QolGuid);
            _impactType = FindPluginType(ImpactGuid);
            _rpgType = FindPluginType(RpgGuid);

            var font = FindGameFont();

            var canvasGo = new GameObject("VoidWroughtModSettings_Canvas");
            canvasGo.transform.SetParent(transform, false);
            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 5000;
            canvasGo.AddComponent<CanvasScaler>();
            canvasGo.AddComponent<GraphicRaycaster>();

            var dim = MakeImage(canvasGo.transform, "Dim", new Color(0f, 0f, 0f, 0.6f));
            Stretch(dim.rectTransform);

            var panelGo = new GameObject("Panel");
            panelGo.transform.SetParent(canvasGo.transform, false);
            _panel = panelGo.AddComponent<RectTransform>();
            _panel.anchorMin = _panel.anchorMax = new Vector2(0.5f, 0.5f);
            _panel.pivot = new Vector2(0.5f, 0.5f);
            _panel.sizeDelta = new Vector2(720f, 640f);
            var panelImg = panelGo.AddComponent<Image>();
            panelImg.color = new Color(0.05f, 0.05f, 0.08f, 0.95f);

            var title = MakeText(panelGo.transform, "MODS", 34, new Color(1f, 0.85f, 0.4f), TextAlignmentOptions.Center);
            var titleRt = title.rectTransform;
            titleRt.anchorMin = titleRt.anchorMax = new Vector2(0.5f, 1f);
            titleRt.pivot = new Vector2(0.5f, 1f);
            titleRt.anchoredPosition = new Vector2(0f, -14f);
            titleRt.sizeDelta = new Vector2(700f, 44f);
            if (font != null) title.font = font;

            var closeBtn = MakeButton(panelGo.transform, "X", 26, new Color(0.8f, 0.3f, 0.3f));
            var closeRt = (RectTransform)closeBtn.transform;
            closeRt.anchorMin = closeRt.anchorMax = new Vector2(1f, 1f);
            closeRt.pivot = new Vector2(1f, 1f);
            closeRt.anchoredPosition = new Vector2(-10f, -10f);
            closeRt.sizeDelta = new Vector2(48f, 40f);
            closeBtn.onClick.AddListener(() => { _visible = false; RestoreCursor(); });

            float y = -70f;
            y = Section(panelGo.transform, "QUALITY OF LIFE", y, font);
            y = QolRows(panelGo.transform, y, font);
            y = Section(panelGo.transform, "IMPACT FRAMES", y, font);
            y = ImpactRows(panelGo.transform, y, font);
            y = Section(panelGo.transform, "RPG SCALING", y, font);
            _rpgLabel = MakeText(panelGo.transform, "", 24, new Color(0.7f, 0.9f, 1f), TextAlignmentOptions.Left);
            var rpgRt = _rpgLabel.rectTransform;
            rpgRt.anchorMin = rpgRt.anchorMax = new Vector2(0f, 1f);
            rpgRt.pivot = new Vector2(0f, 1f);
            rpgRt.anchoredPosition = new Vector2(30f, y - 10f);
            rpgRt.sizeDelta = new Vector2(660f, 60f);
            if (font != null) _rpgLabel.font = font;
            RefreshRpgLabel();

            if (!_visible)
                _canvas.gameObject.SetActive(false);
        }

        private float Section(Transform parent, string text, float y, TMP_FontAsset font)
        {
            var t = MakeText(parent, text, 22, new Color(0.6f, 0.6f, 0.65f), TextAlignmentOptions.Left);
            var rt = t.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(30f, y);
            rt.sizeDelta = new Vector2(660f, 30f);
            if (font != null) t.font = font;
            return y - 40f;
        }

        private float QolRows(Transform parent, float y, TMP_FontAsset font)
        {
            if (_qol == null)
            {
                var t = MakeText(parent, "(VoidWroughtQoL not installed)", 20, Color.gray, TextAlignmentOptions.Left);
                Place(t.rectTransform, 30f, y, 660f, 30f);
                return y - 40f;
            }

            var qt = _qol.GetType();
            object F(string n) => qt.GetField(n, BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(_qol);
            void SF(string n, object v) => qt.GetField(n, BindingFlags.NonPublic | BindingFlags.Instance)?.SetValue(_qol, v);

            y = ToggleRow(parent, "FPS counter", y, font, () => (bool)F("_showFps"), v => SF("_showFps", v));
            y = ToggleRow(parent, "VSync OFF", y, font, () => (bool)F("_vsyncOff"), v => SF("_vsyncOff", v));
            y = ToggleRow(parent, "Custom FOV", y, font, () => (bool)F("_fovEnabled"), v => SF("_fovEnabled", v));
            y = SliderRow(parent, "FOV", 30f, 140f, y, font,
                () => (float)F("_fov"), v => SF("_fov", v), v => ((int)v).ToString());
            y = ToggleRow(parent, "Time scale", y, font, () => (bool)F("_timescaleEnabled"), v => SF("_timescaleEnabled", v));
            y = SliderRow(parent, "Speed", 0.1f, 3f, y, font,
                () => (float)F("_timescale"), v => SF("_timescale", v), v => "x" + v.ToString("0.00"));
            return y - 10f;
        }

        private float ImpactRows(Transform parent, float y, TMP_FontAsset font)
        {
            if (_impactType == null)
            {
                var t = MakeText(parent, "(VoidWroughtImpactFrames not installed)", 20, Color.gray, TextAlignmentOptions.Left);
                Place(t.rectTransform, 30f, y, 660f, 30f);
                return y - 40f;
            }

            object Cfg(string n) => _impactType.GetField(n, BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null);
            T CfgVal<T>(string n)
            {
                var cfg = Cfg(n);
                if (cfg == null) return default;
                var prop = cfg.GetType().GetProperty("Value");
                return prop != null ? (T)prop.GetValue(cfg) : default;
            }
            void CfgSet<T>(string n, T v)
            {
                var cfg = Cfg(n);
                cfg?.GetType().GetProperty("Value")?.SetValue(cfg, v);
            }

            y = ToggleRow(parent, "Hit-stop enabled", y, font,
                () => CfgVal<bool>("EnabledCfg"), v => CfgSet("EnabledCfg", v));
            y = SliderRow(parent, "Duration (s)", 0.02f, 0.3f, y, font,
                () => CfgVal<float>("HitstopDurationCfg"), v => CfgSet("HitstopDurationCfg", v), v => v.ToString("0.00"));
            y = SliderRow(parent, "Slowdown scale", 0.01f, 0.5f, y, font,
                () => CfgVal<float>("HitstopScaleCfg"), v => CfgSet("HitstopScaleCfg", v), v => v.ToString("0.00"));
            y = SliderRow(parent, "Min interval (s)", 0.05f, 0.5f, y, font,
                () => CfgVal<float>("MinIntervalCfg"), v => CfgSet("MinIntervalCfg", v), v => v.ToString("0.00"));
            y = ToggleRow(parent, "Boss hits only", y, font,
                () => CfgVal<bool>("BossHitsOnlyCfg"), v => CfgSet("BossHitsOnlyCfg", v));
            return y - 10f;
        }

        private float ToggleRow(Transform parent, string label, float y, TMP_FontAsset font,
            Func<bool> get, Action<bool> set)
        {
            var lt = MakeText(parent, label, 22, Color.white, TextAlignmentOptions.Left);
            Place(lt.rectTransform, 30f, y, 320f, 34f);
            if (font != null) lt.font = font;

            var btn = MakeButton(parent, get() ? "ON" : "OFF", 22,
                get() ? new Color(0.2f, 0.7f, 0.3f) : new Color(0.6f, 0.2f, 0.2f));
            Place((RectTransform)btn.transform, 560f, y, 110f, 34f);
            btn.onClick.AddListener(() =>
            {
                var nv = !get();
                set(nv);
                var tmp = btn.GetComponentInChildren<TextMeshProUGUI>();
                if (tmp != null)
                {
                    tmp.text = nv ? "ON" : "OFF";
                    tmp.color = nv ? new Color(0.2f, 0.7f, 0.3f) : new Color(0.6f, 0.2f, 0.2f);
                }
            });
            _refreshers.Add(() =>
            {
                var v = get();
                var tmp = btn.GetComponentInChildren<TextMeshProUGUI>();
                if (tmp != null)
                {
                    tmp.text = v ? "ON" : "OFF";
                    tmp.color = v ? new Color(0.2f, 0.7f, 0.3f) : new Color(0.6f, 0.2f, 0.2f);
                }
            });
            return y - 44f;
        }

        private float SliderRow(Transform parent, string label, float min, float max, float y,
            TMP_FontAsset font, Func<float> get, Action<float> set, Func<float, string> fmt)
        {
            var lt = MakeText(parent, label, 22, Color.white, TextAlignmentOptions.Left);
            Place(lt.rectTransform, 30f, y, 280f, 34f);
            if (font != null) lt.font = font;

            var slider = MakeSlider(parent, min, max, get());
            Place((RectTransform)slider.transform, 320f, y + 4f, 320f, 26f);
            var valText = MakeText(parent, fmt(get()), 20, new Color(0.8f, 0.8f, 0.8f), TextAlignmentOptions.Right);
            Place(valText.rectTransform, 650f, y, 60f, 34f);
            if (font != null) valText.font = font;

            slider.onValueChanged.AddListener(v =>
            {
                set(v);
                valText.text = fmt(v);
            });
            _refreshers.Add(() =>
            {
                var v = get();
                slider.SetValueWithoutNotify(v);
                valText.text = fmt(v);
            });
            return y - 44f;
        }

        private void RefreshRpgLabel()
        {
            if (_rpgType == null)
            {
                _rpgLabel.text = "RPG Scaling: not installed";
                return;
            }
            try
            {
                object Prop(string n) => _rpgType.GetProperty(n, BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Public)?.GetValue(null);
                _rpgLabel.text = $"Level {Prop("Level")}  |  DMG bonus +{Prop("TotalDamageBonus")}  |  XP {Prop("Xp")}/{Prop("XpToNext")}";
            }
            catch { _rpgLabel.text = "RPG Scaling: unavailable"; }
        }

        // ---------------- uGUI helpers ----------------

        private TMP_FontAsset FindGameFont()
        {
            try
            {
                foreach (var t in UnityEngine.Object.FindObjectsOfType<TextMeshProUGUI>())
                    if (t.font != null && t.gameObject.activeInHierarchy)
                        return t.font;
            }
            catch { }
            return null;
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private static void Place(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
        }

        private static Image MakeImage(Transform parent, string name, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.color = color;
            return img;
        }

        private TextMeshProUGUI MakeText(Transform parent, string content, float size,
            Color color, TextAlignmentOptions align)
        {
            var go = new GameObject("Text");
            go.transform.SetParent(parent, false);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.text = content;
            tmp.fontSize = size;
            tmp.color = color;
            tmp.alignment = align;
            tmp.raycastTarget = false;
            return tmp;
        }

        private Button MakeButton(Transform parent, string label, float fontSize, Color bg)
        {
            var go = new GameObject("Button");
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.color = bg;
            var btn = go.AddComponent<Button>();
            var colors = btn.colors;
            colors.highlightedColor = new Color(1.2f, 1.2f, 1.2f);
            colors.pressedColor = new Color(0.8f, 0.8f, 0.8f);
            btn.colors = colors;

            var t = MakeText(go.transform, label, fontSize, Color.white, TextAlignmentOptions.Center);
            Stretch(t.rectTransform);
            return btn;
        }

        private static Slider MakeSlider(Transform parent, float min, float max, float value)
        {
            var go = new GameObject("Slider");
            go.transform.SetParent(parent, false);
            var slider = go.AddComponent<Slider>();
            slider.minValue = min;
            slider.maxValue = max;
            slider.value = value;

            var bg = MakeImage(go.transform, "Background", new Color(0.15f, 0.15f, 0.18f));
            var bgRt = bg.rectTransform;
            bgRt.anchorMin = new Vector2(0f, 0.5f);
            bgRt.anchorMax = new Vector2(1f, 0.5f);
            bgRt.pivot = new Vector2(0.5f, 0.5f);
            bgRt.offsetMin = new Vector2(0f, -3f);
            bgRt.offsetMax = new Vector2(0f, 3f);

            var fillArea = new GameObject("Fill Area");
            fillArea.transform.SetParent(go.transform, false);
            var faRt = fillArea.AddComponent<RectTransform>();
            faRt.anchorMin = new Vector2(0f, 0.5f);
            faRt.anchorMax = new Vector2(1f, 0.5f);
            faRt.pivot = new Vector2(0.5f, 0.5f);
            faRt.offsetMin = new Vector2(8f, -3f);
            faRt.offsetMax = new Vector2(-14f, 3f);

            var fill = MakeImage(fillArea.transform, "Fill", new Color(0.9f, 0.75f, 0.3f));
            Stretch(fill.rectTransform);
            fill.rectTransform.offsetMin = Vector2.zero;
            fill.rectTransform.offsetMax = Vector2.zero;

            var handleArea = new GameObject("Handle Slide Area");
            handleArea.transform.SetParent(go.transform, false);
            var haRt = handleArea.AddComponent<RectTransform>();
            haRt.anchorMin = new Vector2(0f, 0.5f);
            haRt.anchorMax = new Vector2(1f, 0.5f);
            haRt.pivot = new Vector2(0.5f, 0.5f);
            haRt.offsetMin = new Vector2(8f, -8f);
            haRt.offsetMax = new Vector2(-8f, 8f);

            var handle = MakeImage(handleArea.transform, "Handle", new Color(0.95f, 0.9f, 0.8f));
            var hRt = handle.rectTransform;
            hRt.sizeDelta = new Vector2(14f, 20f);

            slider.fillRect = fill.rectTransform;
            slider.handleRect = hRt;
            slider.targetGraphic = handle;
            slider.direction = Slider.Direction.LeftToRight;
            return slider;
        }
    }
}
