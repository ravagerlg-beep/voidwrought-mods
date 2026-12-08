using System;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HutongGames.PlayMaker;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Utility.SaveLoad;
using VoidwroughtCore;
using World;

namespace VoidWroughtRPG
{
    [BepInPlugin("dev.local.voidwrought.rpgscaling", "VoidWrought RPG Scaling", "1.4.2")]
    public class RPGScalingPlugin : BaseUnityPlugin
    {
        internal const string XpParam = "RPG XP";
        internal const string LevelParam = "RPG Level";

        internal static ManualLogSource Log;
        internal static ConfigEntry<int> XpPerKillCfg;
        internal static ConfigEntry<int> BossXpBonusCfg;
        internal static ConfigEntry<int> DamagePerLevelCfg;
        internal static ConfigEntry<int> XpBaseCfg;
        internal static ConfigEntry<bool> LogAllKillsCfg;
        internal static ConfigEntry<string> BossKeywordsCfg;
        internal static ConfigEntry<bool> IntegratedHudCfg;
        internal static ConfigEntry<float> XpMultiplierCfg;

        private static int _xp = -1;      // -1 = not loaded yet
        private static int _level = -1;
        private static float _nextLoadAttempt;
        private static bool _loadWarned;
        private static bool _damageLogged;
        private static float _nextDamageLogAttempt;
        private static bool _damageLogWarned;
        private static float _lastBossXpTime = -999f;

        private static bool _overlayVisible;
        private static Rect _window = new Rect(30, 140, 280, 120);
        private static string _toast = "";
        private static float _toastUntil;

        private GameObject _hud;
        private TextMeshProUGUI _hudText;
        private Image _hudBarFill;
        private GameObject _hudBarBg;
        private float _hudBarShown;
        private bool _hudActive;

        private GameObject _xpBarClone;
        private SlicedFilledImage _xpFill;
        private SlicedFilledImage _xpTrail;
        private float _xpTrailShown;
        private bool _xpBarCloneFailed;

        private static RPGScalingPlugin _instance;

        private void Awake()
        {
            _instance = this;
            Log = Logger;
            XpPerKillCfg = Config.Bind("RPG", "XpPerKill", 10,
                "XP granted per enemy kill.");
            BossXpBonusCfg = Config.Bind("RPG", "BossXpBonus", 100,
                "Bonus XP granted when a boss is slain (banner event or boss-named kill).");
            DamagePerLevelCfg = Config.Bind("RPG", "DamagePerLevel", 2,
                "Flat damage bonus per level.");
            XpBaseCfg = Config.Bind("RPG", "XpBase", 200,
                "Base XP cost; level N -> N+1 costs XpBase * N.");
            LogAllKillsCfg = Config.Bind("RPG", "LogAllKills", true,
                "Log scene/FSM/object name of every enemy kill (used to identify bosses).");
            BossKeywordsCfg = Config.Bind("RPG", "BossKeywords",
                "boss,council,alchemist,scholar,myrmidon,fermented,screamer,skychild," +
                "astronomer,pustulant,indexer,archaeologist,weeper,herald,overseer," +
                "eternalengine,eternal engine,thefont,the font,fontboss,font boss,thefirst,the first",
                "Comma-separated keywords matched against enemy names AND boss banner " +
                "localization keys (case-insensitive).");
            IntegratedHudCfg = Config.Bind("RPG", "IntegratedHud", true,
                "Show level/XP/damage bonus using the game's own font and canvas style.");
            XpMultiplierCfg = Config.Bind("RPG", "XpMultiplier", 1.0f,
                "Multiplier applied to all XP gains (kills and boss bonus).");

            new Harmony("dev.local.voidwrought.rpgscaling").PatchAll();
            DontDestroyOnLoad(gameObject);
            Log.LogInfo($"RPG Scaling loaded. {XpPerKillCfg.Value} XP/kill, +{DamagePerLevelCfg.Value} dmg/level. Press F3 for status.");
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.F3))
                _overlayVisible = !_overlayVisible;

            TryLoadProgress();
            TryLogDamageValues();
            UpdateHud();
        }

        private void OnGUI()
        {
            if (_overlayVisible && ProgressLoaded)
            {
                _window = GUI.Window(0x525047, _window, DrawWindow, "RPG Scaling");
            }

            if (!string.IsNullOrEmpty(_toast) && Time.unscaledTime < _toastUntil)
            {
                var style = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 20,
                    alignment = TextAnchor.UpperCenter,
                    normal = { textColor = new Color(1f, 0.85f, 0.3f) }
                };
                GUI.Label(new Rect(0, 60, Screen.width, 30), _toast, style);
            }
        }

        private static void DrawWindow(int id)
        {
            GUILayout.Label($"Level: {Level}");
            GUILayout.Label($"XP: {Xp} / {XpToNext} (next level)");
            GUILayout.Label($"Damage bonus: +{TotalDamageBonus}");
            if (GUILayout.Button("Reset progress"))
                ResetProgress();
            GUI.DragWindow(new Rect(0, 0, 10000, 20));
        }

        internal static void ResetProgress()
        {
            _xp = 0;
            _level = 1;
            SaveProgress();
            RefreshHudText();
            Log?.LogInfo("RPG progress reset");
        }

        // ---------------- Progress ----------------

        internal static bool ProgressLoaded => _level >= 1;
        internal static int Level => Math.Max(1, _level);
        internal static int Xp => Math.Max(0, _xp);
        internal static int XpToNext => XpBaseCfg.Value * Level;
        internal static int TotalDamageBonus => (Level - 1) * DamagePerLevelCfg.Value;

        private void TryLoadProgress()
        {
            if (_level >= 1 || Time.unscaledTime < _nextLoadAttempt)
                return;
            _nextLoadAttempt = Time.unscaledTime + 1f;
            try
            {
                var saveData = Core.SaveLoad?.SaveData;
                var playthrough = saveData?.GetLatestPlaythrough();
                if (playthrough == null)
                    return;

                _xp = playthrough.GlobalParameters.TryGetValue(XpParam, out var xp) ? xp.Value : 0;
                _level = playthrough.GlobalParameters.TryGetValue(LevelParam, out var lv) ? lv.Value : 1;
                if (_level < 1)
                    _level = 1;
                RefreshHudText();
            }
            catch (Exception e)
            {
                if (!_loadWarned)
                {
                    _loadWarned = true;
                    Log?.LogWarning($"Could not load RPG progress: {e.Message}");
                }
            }
        }

        private static void SetParamValue(string name, int value)
        {
            var playthrough = Core.SaveLoad.SaveData.GetLatestPlaythrough();
            playthrough.GlobalParameters[name] = new GlobalParameterRuntime(name, value, 0);
        }

        private static void SaveProgress()
        {
            try
            {
                if (Core.SaveLoad != null && Core.SaveLoad.SaveDataCreated)
                {
                    SetParamValue(XpParam, Xp);
                    SetParamValue(LevelParam, Level);
                }
            }
            catch (Exception e)
            {
                Log?.LogWarning($"Could not save RPG progress: {e.Message}");
            }
        }

        // ---------------- Kill / banner events ----------------

        internal static void ShowToast(string text, float seconds = 2.5f)
        {
            _toast = text;
            _toastUntil = Time.unscaledTime + seconds;
            try
            {
                if (Core.UI != null && Core.UI.HeroItemIndicator != null)
                {
                    Core.UI.HeroItemIndicator.Pop(text);
                    return;
                }
            }
            catch { }
        }

        internal static void OnEnemyKilled(Damageable damageable)
        {
            if (damageable.gameObject.layer != LayerMask.NameToLayer("Enemy Body"))
                return;

            var sceneName = SceneManager.GetActiveScene().name;
            var fsmName = damageable.stateMachine != null ? damageable.stateMachine.FsmName : "";
            var goName = damageable.gameObject.name;
            var parentName = damageable.transform.parent != null ? damageable.transform.parent.name : "";
            var rootName = damageable.transform.root.name;

            if (LogAllKillsCfg.Value)
                Log?.LogInfo($"[Kill] scene='{sceneName}' fsm='{fsmName}' go='{goName}' parent='{parentName}' root='{rootName}'");

            var namesBlob = fsmName + "|" + goName + "|" + parentName + "|" + rootName;
            // Boss-named kills are excluded from regular XP; the boss banner
            // event grants the full boss XP reward instead.
            if (MatchesKeywords(sceneName + "|" + namesBlob))
            {
                Log?.LogInfo($"[Kill skipped - boss name match] '{namesBlob}'");
                return;
            }

            GrantXp(XpPerKillCfg.Value, false, goName, sceneName);
        }

        internal static void OnImportantEvent(string category, string key)
        {
            var fullKey = category + "/" + key;
            Log?.LogInfo($"[Event] {fullKey}");

            if (!MatchesKeywords(fullKey))
                return;

            // Dedupe: boss banners can fire once per phase; ignore repeats <5s apart.
            if (Time.unscaledTime - _lastBossXpTime < 5f)
                return;
            _lastBossXpTime = Time.unscaledTime;

            GrantXp(XpPerKillCfg.Value + BossXpBonusCfg.Value, true, key, "banner");
        }

        private static bool MatchesKeywords(string text)
        {
            var keywords = BossKeywordsCfg.Value.Split(',');
            foreach (var raw in keywords)
            {
                var kw = raw.Trim();
                if (kw.Length == 0)
                    continue;
                if (text.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        private static void GrantXp(int amount, bool isBoss, string label, string sceneName)
        {
            if (!ProgressLoaded || amount <= 0)
                return;

            var mult = XpMultiplierCfg != null ? XpMultiplierCfg.Value : 1f;
            amount = Mathf.Max(1, Mathf.RoundToInt(amount * mult));

            _xp += amount;
            var leveledUp = false;
            while (_xp >= XpToNext)
            {
                _xp -= XpToNext;
                _level++;
                leveledUp = true;
            }
            if (leveledUp)
                _damageLogged = false; // re-log effective damage with new bonus
            SaveProgress();
            RefreshHudText();

            if (isBoss)
            {
                Log?.LogInfo($"[Boss slain] '{label}' — +{amount} XP");
                ShowToast($"BOSS SLAIN! +{amount} XP", 3f);
            }
            else if (leveledUp)
            {
                ShowToast($"LEVEL UP! Level {Level} (+{TotalDamageBonus} dmg)", 3f);
            }
        }

        // ---------------- Damage logging ----------------

        private void TryLogDamageValues()
        {
            if (_damageLogged || Time.unscaledTime < _nextDamageLogAttempt)
                return;
            _nextDamageLogAttempt = Time.unscaledTime + 1f;
            try
            {
                if (Core.SaveLoad == null || !Core.SaveLoad.SaveDataCreated
                    || Core.Player == null || Core.Player.Player == null || !Core.Player.Inventory.Initialized)
                    return;

                var hurtboxes = UnityEngine.Object.FindObjectsOfType<PlayerBasicAttackHurtbox>();
                if (hurtboxes.Length == 0)
                    return;

                _damageLogged = true;
                foreach (var h in hurtboxes)
                {
                    Log?.LogInfo($"[Damage] {h.gameObject.name}: base={h.damageAmount} charge={h.IsChargeAttack} " +
                        $"effective={h.Damage} (incl. +{TotalDamageBonus} RPG bonus)");
                }
            }
            catch (Exception e)
            {
                if (!_damageLogWarned)
                {
                    _damageLogWarned = true;
                    Log?.LogWarning($"Damage logging failed: {e.Message}");
                }
            }
        }

        // ---------------- Integrated HUD ----------------

        private void UpdateHud()
        {
            if (!IntegratedHudCfg.Value)
            {
                if (_hudActive && _hud != null)
                {
                    _hud.SetActive(false);
                    _hudActive = false;
                }
                return;
            }

            var shouldShow = ProgressLoaded;

            if (_hudActive && _hudBarFill != null)
            {
                var target = Mathf.Clamp01((float)Xp / Mathf.Max(1, XpToNext));
                _hudBarShown = Mathf.Lerp(_hudBarShown, target, Time.unscaledDeltaTime * 8f);
                _hudBarFill.fillAmount = _hudBarShown;
            }

            if (_hudActive && ProgressLoaded)
            {
                EnsureXpBar();
                UpdateXpBar();
            }

            if (shouldShow == _hudActive)
                return;

            if (shouldShow)
            {
                EnsureHud();
                if (_hud != null)
                {
                    _hud.SetActive(true);
                    _hudActive = true;
                    RefreshHudText();
                }
            }
            else if (_hud != null)
            {
                _hud.SetActive(false);
                _hudActive = false;
            }
        }

        private void EnsureHud()
        {
            if (_hud != null)
                return;

            try
            {
                var go = new GameObject("VoidWroughtRPG_HUD");
                var canvas = go.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 3500;

                var textGo = new GameObject("RPGText");
                textGo.transform.SetParent(go.transform, false);
                var tmp = textGo.AddComponent<TextMeshProUGUI>();

                var donor = UnityEngine.Object.FindObjectsOfType<TextMeshProUGUI>()
                    .FirstOrDefault(t => t.font != null && t.gameObject.activeInHierarchy);
                if (donor != null)
                {
                    tmp.font = donor.font;
                    if (donor.fontSharedMaterial != null)
                        tmp.fontSharedMaterial = donor.fontSharedMaterial;
                }

                var rt = tmp.rectTransform;
                rt.anchorMin = new Vector2(1f, 0f);
                rt.anchorMax = new Vector2(1f, 0f);
                rt.pivot = new Vector2(1f, 0f);
                rt.anchoredPosition = new Vector2(-24f, 14f);
                rt.sizeDelta = new Vector2(120f, 40f);

                tmp.fontSize = 26f;
                tmp.color = Color.white;
                tmp.alignment = TextAlignmentOptions.Right;
                tmp.raycastTarget = false;

                var barBgGo = new GameObject("XPBarBg");
                barBgGo.transform.SetParent(go.transform, false);
                var barBgRt = barBgGo.AddComponent<RectTransform>();
                barBgRt.anchorMin = barBgRt.anchorMax = new Vector2(1f, 0f);
                barBgRt.pivot = new Vector2(1f, 0f);
                barBgRt.anchoredPosition = new Vector2(-160f, 60f);
                barBgRt.sizeDelta = new Vector2(320f, 12f);
                var barBg = barBgGo.AddComponent<Image>();
                barBg.color = new Color(0.08f, 0.08f, 0.1f, 0.85f);
                barBg.raycastTarget = false;

                var barFillGo = new GameObject("XPBarFill");
                barFillGo.transform.SetParent(barBgGo.transform, false);
                var barFillRt = barFillGo.AddComponent<RectTransform>();
                barFillRt.anchorMin = Vector2.zero;
                barFillRt.anchorMax = Vector2.one;
                barFillRt.offsetMin = new Vector2(2f, 2f);
                barFillRt.offsetMax = new Vector2(-2f, -2f);
                var barFill = barFillGo.AddComponent<Image>();
                barFill.color = new Color(1f, 0.85f, 0.3f);
                barFill.type = Image.Type.Filled;
                barFill.fillMethod = Image.FillMethod.Horizontal;
                barFill.fillOrigin = (int)Image.OriginHorizontal.Left;
                barFill.fillAmount = 0f;
                barFill.raycastTarget = false;

                _hud = go;
                _hudText = tmp;
                _hudBarFill = barFill;
                _hudBarBg = barBgGo;
                _hudBarShown = Mathf.Clamp01((float)Xp / Mathf.Max(1, XpToNext));
                barFill.fillAmount = _hudBarShown;
            }
            catch (Exception e)
            {
                Log?.LogWarning($"HUD creation failed: {e.Message}");
            }
        }

        private static void RefreshHudText()
        {
            var instance = _instance;
            if (instance?._hudText == null)
                return;
            instance._hudText.text = $"LV {Level}";
        }

        // ---------------- Native XP bar (cloned HealthBar) ----------------

        private void EnsureXpBar()
        {
            if (_xpBarClone != null || _xpBarCloneFailed)
                return;

            try
            {
                var src = UnityEngine.Object.FindObjectsOfType<UI.HUD.HealthBar>()
                    .FirstOrDefault(h => h.gameObject.scene.IsValid());
                if (src == null)
                    return; // HUD not spawned yet, retry next frame

                var clone = UnityEngine.Object.Instantiate(src.gameObject);
                clone.name = "RPG_XPBar";
                // Reparent into OUR canvas so it shares pixel coordinates with the LV text
                // (the game HUD canvas has its own CanvasScaler/reference resolution)
                clone.transform.SetParent(_hud.transform, false);

                var hb = clone.GetComponent<UI.HUD.HealthBar>();
                SlicedFilledImage fill = null, trail = null;
                if (hb != null)
                {
                    var t = typeof(UI.HUD.HealthBar);
                    fill = t.GetField("standardBar", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(hb) as SlicedFilledImage;
                    trail = t.GetField("reduceBar", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(hb) as SlicedFilledImage;
                    UnityEngine.Object.Destroy(hb);
                }
                if (fill == null)
                {
                    var fills = clone.GetComponentsInChildren<SlicedFilledImage>(true);
                    if (fills.Length >= 2) { fill = fills[0]; trail = fills[1]; }
                    else if (fills.Length == 1) fill = fills[0];
                }
                if (fill == null)
                {
                    UnityEngine.Object.Destroy(clone);
                    _xpBarCloneFailed = true;
                    Log?.LogWarning("XP bar clone: no SlicedFilledImage found, keeping custom bar");
                    return;
                }

                // Hide health-specific children: slave HP pips (PlayMakerFSMs) and segment ticks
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

                // Reposition beside the level text (bottom-right), vertically centered on it
                var rt = clone.GetComponent<RectTransform>();
                if (rt != null)
                {
                    rt.anchorMin = new Vector2(1f, 0f);
                    rt.anchorMax = new Vector2(1f, 0f);
                    rt.pivot = new Vector2(1f, 0.5f);
                    rt.anchoredPosition = new Vector2(-160f, 34f);
                }

                // Green XP bar: bright fill, darker trail
                var green = new Color(0.25f, 0.95f, 0.35f);
                var greenDim = new Color(0.12f, 0.6f, 0.2f);
                if (fill != null) fill.color = green;
                if (trail != null) trail.color = greenDim;

                _xpBarClone = clone;
                _xpFill = fill;
                _xpTrail = trail;
                _xpTrailShown = Mathf.Clamp01((float)Xp / Mathf.Max(1, XpToNext));
                if (_hudBarBg != null)
                    _hudBarBg.SetActive(false);
                Log?.LogInfo("XP bar: cloned native HealthBar");
            }
            catch (Exception e)
            {
                _xpBarCloneFailed = true;
                Log?.LogWarning($"XP bar clone failed: {e.Message}");
            }
        }

        private void UpdateXpBar()
        {
            if (_xpFill == null)
                return;
            var ratio = Mathf.Clamp01((float)Xp / Mathf.Max(1, XpToNext));
            _xpFill.fillAmount = ratio;
            if (_xpTrail != null)
            {
                _xpTrailShown = Mathf.Lerp(_xpTrailShown, ratio, Time.unscaledDeltaTime * 3f);
                _xpTrail.fillAmount = _xpTrailShown;
            }
        }
    }

    [HarmonyPatch(typeof(World.Damageable), "Kill")]
    internal static class DamageableKillPatch
    {
        private static void Prefix(World.Damageable __instance)
        {
            try
            {
                RPGScalingPlugin.OnEnemyKilled(__instance);
            }
            catch (Exception e)
            {
                RPGScalingPlugin.Log?.LogError($"OnEnemyKilled failed: {e}");
            }
        }
    }

    [HarmonyPatch(typeof(PlayMakerActions.ShowImportantEventIndicator), "OnEnter")]
    internal static class ImportantEventPatch
    {
        private static void Prefix(PlayMakerActions.ShowImportantEventIndicator __instance)
        {
            try
            {
                RPGScalingPlugin.OnImportantEvent(
                    __instance.localizationCategory.Value,
                    __instance.localizationKey.Value);
            }
            catch (Exception e)
            {
                RPGScalingPlugin.Log?.LogError($"OnImportantEvent failed: {e}");
            }
        }
    }

    [HarmonyPatch(typeof(HurtboxBase), "get_Damage")]
    internal static class PlayerDamagePatch
    {
        private static void Postfix(HurtboxBase __instance, ref int __result)
        {
            if (__instance is PlayerBasicAttackHurtbox)
                __result += RPGScalingPlugin.TotalDamageBonus;
        }
    }
}
