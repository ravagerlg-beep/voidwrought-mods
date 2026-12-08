using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using VoidwroughtCore;
using World;

namespace VoidWroughtBossBar
{
    [BepInPlugin("dev.local.voidwrought.bossbar", "VoidWrought Boss Bar", "1.3.0")]
    public class BossBarPlugin : BaseUnityPlugin
    {
        internal static ManualLogSource Log;
        internal static ConfigEntry<bool> EnabledCfg;
        internal static ConfigEntry<string> BossKeywordsCfg;
        internal static ConfigEntry<string> BossColorCfg;
        internal static ConfigEntry<float> BarWidthCfg;
        internal static ConfigEntry<float> ShowDelayCfg;

        private static BossBarPlugin _instance;
        private static readonly Dictionary<int, float> _lastHit = new Dictionary<int, float>();
        private static readonly Dictionary<int, int> _dmgToRoot = new Dictionary<int, int>();

        private class BossGroup
        {
            public Transform Root;
            public string Name;
            public readonly List<Damageable> Members = new List<Damageable>();
            public int MaxSum;
            public int HealthSum;
        }

        private readonly Dictionary<int, BossGroup> _groups = new Dictionary<int, BossGroup>();
        private readonly Dictionary<int, int> _maxHealth = new Dictionary<int, int>();
        private readonly Dictionary<int, int> _rootMax = new Dictionary<int, int>();
        private readonly Dictionary<int, int> _countedRoot = new Dictionary<int, int>();

        private GameObject _canvasGo;
        private Canvas _canvas;
        private GameObject _barRoot;
        private Image _fallbackFill;
        private Image _fallbackBg;
        private SlicedFilledImage _fill;
        private SlicedFilledImage _trail;
        private float _trailShown;
        private bool _barBuilt;
        private bool _usingNative;
        private BossGroup _active;
        private int _lastBannerRootId = -1;
        private float _hideAt = -1f;
        private float _nextScan;

        private void Awake()
        {
            _instance = this;
            Log = Logger;
            EnabledCfg = Config.Bind("BossBar", "Enabled", true, "Show a boss health bar at the bottom of the screen.");
            BossKeywordsCfg = Config.Bind("BossBar", "ExtraBossKeywords", "",
                "Optional extra keywords (comma-separated) matched against boss object names. Leave empty to only track the built-in main-boss table.");
            BossColorCfg = Config.Bind("BossBar", "BossColor", "red",
                "Fill color: red, darkred, purple, blue, green.");
            BarWidthCfg = Config.Bind("BossBar", "BarWidth", 620f, "Width of the boss bar in pixels.");
            ShowDelayCfg = Config.Bind("BossBar", "ShowDelay", 1.5f,
                "Seconds a boss bar stays visible after the boss stops being hit / dies.");

            new Harmony("dev.local.voidwrought.bossbar").PatchAll();
            DontDestroyOnLoad(gameObject);
            Log.LogInfo("Boss Bar loaded.");
        }

        private void Update()
        {
            if (!EnabledCfg.Value)
            {
                SetBarVisible(false);
                return;
            }

            if (Time.unscaledTime >= _nextScan)
            {
                _nextScan = Time.unscaledTime + 0.3f;
                ScanBosses();
            }

            SelectActiveBoss();
            UpdateBar();
        }

        // ---------------- Boss detection ----------------

        // Real boss names mapped from internal asset/object names found in the
        // game's addressables bundles. Keys are matched case-insensitively
        // against the boss root object name.
        private static readonly (string[] Keys, string Name)[] BossTable =
        {
            (new[]{"council"}, "THE COUNCIL"),
            (new[]{"alchemist"}, "THE ALCHEMIST"),
            (new[]{"scholar", "lostscholar"}, "TIME-LOST SCHOLAR"),
            (new[]{"myrmidon"}, "THE MYRMIDON"),
            (new[]{"fermented"}, "THE FERMENTED"),
            (new[]{"screamer", "uut"}, "UUT THE SCREAMER"),
            (new[]{"skychild", "orcus"}, "THE SKYCHILD"),
            (new[]{"astronomer"}, "THE ASTRONOMER"),
            (new[]{"pustulant"}, "THE PUSTULANT PRINCE"),
            (new[]{"indexer"}, "THE ABSOLUTE INDEXER"),
            (new[]{"archaeologist"}, "OSE THE ARCHAEOLOGIST"),
            (new[]{"weeper"}, "THE WEEPER"),
            (new[]{"herald"}, "THE HERALD"),
            (new[]{"overseer"}, "THE OVERSEER"),
            (new[]{"eternalengine", "eternal engine", "comp_boss_engine", "aba_engine"}, "THE ETERNAL ENGINE"),
            (new[]{"thefont", "the font", "fontboss", "font boss", "font controller"}, "THE FONT"),
            (new[]{"thefirst", "the first", "first head"}, "THE FIRST"),
        };

        private static bool NameMatches(string text)
        {
            // Only the built-in main-boss table is used by default — generic
            // keywords like "boss" match encounter/zone containers and group
            // every enemy in the area into one bar.
            var keywords = BossKeywordsCfg.Value ?? "";
            foreach (var raw in keywords.Split(','))
            {
                var kw = raw.Trim();
                if (kw.Length == 0)
                    continue;
                if (text.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            foreach (var (keys, _) in BossTable)
            {
                foreach (var k in keys)
                {
                    if (text.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0)
                        return true;
                }
            }
            return false;
        }

        private static string ResolveBossName(string rawName)
        {
            foreach (var (keys, name) in BossTable)
            {
                foreach (var k in keys)
                {
                    if (rawName.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0)
                        return name;
                }
            }
            return CleanBossName(rawName);
        }

        private static Transform FindBossRoot(Damageable d)
        {
            Transform best = null;
            var t = d.transform;
            while (t != null)
            {
                if (NameMatches(t.name))
                    best = t;
                t = t.parent;
            }
            // Also match the damageable's own FSM name
            try
            {
                var fsmName = d.stateMachine?.Fsm?.Name;
                if (fsmName != null && NameMatches(fsmName) && best == null)
                    best = d.transform;
            }
            catch { }
            return best;
        }

        private static int SafeHealth(Damageable d)
        {
            try { return d.Health; }
            catch { return 0; }
        }

        private void ScanBosses()
        {
            _groups.Clear();
            Damageable[] all;
            try { all = UnityEngine.Object.FindObjectsOfType<Damageable>(); }
            catch { return; }

            foreach (var d in all)
            {
                if (d == null)
                    continue;
                Transform root;
                try { root = FindBossRoot(d); }
                catch { continue; }
                if (root == null)
                    continue;

                var rootId = root.GetInstanceID();
                if (!_groups.TryGetValue(rootId, out var g))
                {
                    g = new BossGroup { Root = root, Name = root.name };
                    _groups[rootId] = g;
                }
                g.Members.Add(d);
            }

            foreach (var g in _groups.Values)
            {
                var rootId = g.Root.GetInstanceID();
                g.HealthSum = 0;
                g.MaxSum = _rootMax.TryGetValue(rootId, out var rm) ? rm : 0;
                foreach (var d in g.Members)
                {
                    var id = d.GetInstanceID();
                    var hp = SafeHealth(d);
                    if (hp > 0)
                    {
                        if (!_maxHealth.TryGetValue(id, out var mx) || hp > mx)
                            _maxHealth[id] = hp;
                    }
                    g.HealthSum += hp;

                    // Count each member's max health toward the root exactly once,
                    // so destroyed parts don't shrink the denominator
                    if (!_countedRoot.TryGetValue(id, out var cr) || cr != rootId)
                    {
                        _countedRoot[id] = rootId;
                        var mx = _maxHealth.TryGetValue(id, out var m) ? m : hp;
                        _rootMax[rootId] = (_rootMax.TryGetValue(rootId, out var cur) ? cur : 0) + mx;
                        g.MaxSum = _rootMax[rootId];
                    }
                }
            }
        }

        private void SelectActiveBoss()
        {
            BossGroup best = null;
            float bestTime = -1f;
            foreach (var g in _groups.Values)
            {
                if (g.HealthSum <= 0 || g.MaxSum <= 0)
                    continue;
                var rootId = g.Root.GetInstanceID();
                _lastHit.TryGetValue(rootId, out var t);
                // A boss that was never hit still shows if it's the only candidate and recently spawned
                if (t > bestTime)
                {
                    bestTime = t;
                    best = g;
                }
            }

            // Only show bosses that were hit recently — a damaged-but-untouched
            // boss must not hold the bar open forever
            if (best != null)
            {
                var rootId = best.Root.GetInstanceID();
                _lastHit.TryGetValue(rootId, out var t);
                var recentlyHit = t > 0 && Time.unscaledTime - t < 30f;
                if (!recentlyHit)
                    best = null;
            }

            _active = best;
            if (_active == null)
            {
                _lastBannerRootId = -1;
                if (_hideAt < 0f)
                    _hideAt = Time.unscaledTime + ShowDelayCfg.Value;
                if (Time.unscaledTime >= _hideAt)
                    SetBarVisible(false);
            }
            else
            {
                _hideAt = -1f;
            }
        }

        // ---------------- Bar UI ----------------

        private void SetBarVisible(bool visible)
        {
            if (_barRoot != null && _barRoot.activeSelf != visible)
                _barRoot.SetActive(visible);
        }

        private void EnsureCanvas()
        {
            if (_canvasGo != null)
                return;
            _canvasGo = new GameObject("VoidWroughtBossBar_Canvas");
            _canvasGo.transform.SetParent(transform, false);
            _canvas = _canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 4000;
            var scaler = _canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
        }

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

        private void EnsureBar()
        {
            if (_barBuilt)
                return;
            _barBuilt = true;
            EnsureCanvas();

            var font = FindGameFont();
            var width = BarWidthCfg.Value;

            _barRoot = new GameObject("BossBar");
            _barRoot.transform.SetParent(_canvasGo.transform, false);
            var rootRt = _barRoot.AddComponent<RectTransform>();
            rootRt.anchorMin = rootRt.anchorMax = new Vector2(0.5f, 0f);
            rootRt.pivot = new Vector2(0.5f, 0f);
            rootRt.anchoredPosition = new Vector2(0f, 46f);
            rootRt.sizeDelta = new Vector2(width + 40f, 90f);

            // Boss name label intentionally omitted — internal object names are
            // shown instead of real boss names, which looks bad. Name-matching
            // logic is kept for future use once real boss names are mapped.

            TryBuildNativeBar(width, font);
            if (!_usingNative)
                BuildFallbackBar(width);
        }

        private void TryBuildNativeBar(float width, TMP_FontAsset font)
        {
            try
            {
                var src = UnityEngine.Object.FindObjectsOfType<UI.HUD.HealthBar>()
                    .FirstOrDefault(h => h.gameObject.scene.IsValid());
                if (src == null)
                    return;

                var clone = UnityEngine.Object.Instantiate(src.gameObject);
                clone.name = "BossBar_Native";
                clone.transform.SetParent(_barRoot.transform, false);

                var hb = clone.GetComponent<UI.HUD.HealthBar>();
                if (hb != null)
                {
                    hb.enabled = false;
                    var t = typeof(UI.HUD.HealthBar);
                    _fill = t.GetField("standardBar", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(hb) as SlicedFilledImage;
                    _trail = t.GetField("reduceBar", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(hb) as SlicedFilledImage;
                    UnityEngine.Object.Destroy(hb);
                }
                if (_fill == null)
                {
                    var fills = clone.GetComponentsInChildren<SlicedFilledImage>(true);
                    if (fills.Length >= 2) { _fill = fills[0]; _trail = fills[1]; }
                    else if (fills.Length == 1) _fill = fills[0];
                }
                if (_fill == null)
                {
                    UnityEngine.Object.Destroy(clone);
                    return;
                }

                foreach (var child in clone.GetComponentsInChildren<Transform>(true))
                {
                    if (child == clone.transform)
                        continue;
                    if (child.GetComponentsInChildren<PlayMakerFSM>(true).Length > 0)
                    {
                        child.gameObject.SetActive(false);
                        continue;
                    }
                    if (child.name.IndexOf("segment", StringComparison.OrdinalIgnoreCase) >= 0)
                        child.gameObject.SetActive(false);
                }

                var rt = clone.GetComponent<RectTransform>();
                if (rt != null)
                {
                    rt.anchorMin = new Vector2(0.5f, 0f);
                    rt.anchorMax = new Vector2(0.5f, 0f);
                    rt.pivot = new Vector2(0.5f, 0f);
                    rt.anchoredPosition = new Vector2(0f, 40f);
                    rt.sizeDelta = new Vector2(width, rt.sizeDelta.y);
                }

                var col = ParseColor(BossColorCfg.Value);
                _fill.color = col;
                _trail.color = new Color(col.r * 0.55f, col.g * 0.55f, col.b * 0.55f);
                _usingNative = true;
            }
            catch (Exception e)
            {
                Log?.LogWarning($"Native boss bar failed: {e.Message}");
            }
        }

        private void BuildFallbackBar(float width)
        {
            var bgGo = new GameObject("FallbackBg");
            bgGo.transform.SetParent(_barRoot.transform, false);
            var bgRt = bgGo.AddComponent<RectTransform>();
            bgRt.anchorMin = bgRt.anchorMax = new Vector2(0.5f, 0f);
            bgRt.pivot = new Vector2(0.5f, 0f);
            bgRt.anchoredPosition = new Vector2(0f, 40f);
            bgRt.sizeDelta = new Vector2(width, 22f);
            _fallbackBg = bgGo.AddComponent<Image>();
            _fallbackBg.color = new Color(0.05f, 0.05f, 0.05f, 0.9f);
            _fallbackBg.raycastTarget = false;

            var fillGo = new GameObject("FallbackFill");
            fillGo.transform.SetParent(bgGo.transform, false);
            var fillRt = fillGo.AddComponent<RectTransform>();
            fillRt.anchorMin = Vector2.zero;
            fillRt.anchorMax = Vector2.one;
            fillRt.offsetMin = new Vector2(2f, 2f);
            fillRt.offsetMax = new Vector2(-2f, -2f);
            _fallbackFill = fillGo.AddComponent<Image>();
            _fallbackFill.color = ParseColor(BossColorCfg.Value);
            _fallbackFill.type = Image.Type.Filled;
            _fallbackFill.fillMethod = Image.FillMethod.Horizontal;
            _fallbackFill.fillOrigin = (int)Image.OriginHorizontal.Left;
            _fallbackFill.fillAmount = 1f;
            _fallbackFill.raycastTarget = false;
        }

        private static Color ParseColor(string name)
        {
            switch ((name ?? "red").ToLowerInvariant())
            {
                case "darkred": return new Color(0.55f, 0.05f, 0.05f);
                case "purple": return new Color(0.6f, 0.2f, 0.8f);
                case "blue": return new Color(0.2f, 0.4f, 0.9f);
                case "green": return new Color(0.2f, 0.8f, 0.3f);
                default: return new Color(0.85f, 0.1f, 0.1f);
            }
        }

        private void UpdateBar()
        {
            if (_active == null)
                return;

            EnsureBar();
            if (_barRoot == null)
                return;

            var rootId = _active.Root.GetInstanceID();
            if (rootId != _lastBannerRootId)
            {
                _lastBannerRootId = rootId;
                ShowBossBanner(ResolveBossName(_active.Name));
            }

            var ratio = _active.MaxSum > 0
                ? Mathf.Clamp01((float)_active.HealthSum / _active.MaxSum)
                : 0f;

            if (_usingNative && _fill != null)
            {
                _fill.fillAmount = ratio;
                if (_trail != null)
                {
                    _trailShown = Mathf.Lerp(_trailShown, ratio, Time.unscaledDeltaTime * 3f);
                    _trail.fillAmount = _trailShown;
                }
            }
            else if (_fallbackFill != null)
            {
                _fallbackFill.fillAmount = ratio;
            }

            SetBarVisible(true);
        }

        // ---------------- Boss name banner ----------------

        private static string CleanBossName(string raw)
        {
            if (string.IsNullOrEmpty(raw))
                return "BOSS";
            var s = System.Text.RegularExpressions.Regex.Replace(raw, @"_\d+$", "");
            s = System.Text.RegularExpressions.Regex.Replace(s, @"\s*\(\d+\)\s*$", "");
            var parts = s.Split(' ');
            var kept = new List<string>();
            foreach (var p in parts)
            {
                var w = p.Trim();
                if (w.Length == 0)
                    continue;
                var lower = w.ToLowerInvariant();
                if (lower == "enemy" || lower == "boss" || lower == "support" ||
                    lower == "miniboss" || lower == "mini" || lower == "container")
                    continue;
                // drop ALL-CAPS region/area prefixes like SUR, OLD, COM, VOI, SHARED
                bool allCaps = w.All(c => !char.IsLetter(c) || char.IsUpper(c));
                if (allCaps && kept.Count == 0 && w.Length <= 6)
                    continue;
                kept.Add(w);
            }
            var name = string.Join(" ", kept).Trim();
            if (name.Length == 0)
                return "BOSS";
            return name.ToUpperInvariant();
        }

        private static void ShowBossBanner(string displayName)
        {
            try
            {
                if (Core.UI != null && Core.UI.HeroItemIndicator != null)
                    Core.UI.HeroItemIndicator.Pop(displayName);
            }
            catch { }
        }

        // ---------------- Harmony: track boss hits ----------------

        internal static void OnDamageableHit(Damageable d)
        {
            try
            {
                var inst = _instance;
                if (inst == null)
                    return;
                var dmgId = d.GetInstanceID();
                if (!_dmgToRoot.TryGetValue(dmgId, out var rootId))
                {
                    var root = FindBossRoot(d);
                    rootId = root != null ? root.GetInstanceID() : -1;
                    _dmgToRoot[dmgId] = rootId;
                }
                if (rootId > 0)
                    _lastHit[rootId] = Time.unscaledTime;
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(Damageable), "ChangeHealthBy")]
    internal static class DamageableHitPatch
    {
        private static void Postfix(Damageable __instance)
        {
            try
            {
                BossBarPlugin.OnDamageableHit(__instance);
            }
            catch { }
        }
    }
}
