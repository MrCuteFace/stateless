using System.Collections;
using UnityEngine;
using Stateless.FX;
using Stateless.Player;
using Stateless.World;
using Ugui = UnityEngine.UI;

namespace Stateless.UI
{
    /// <summary>
    /// Screen-space HUD (PLAN 6.5): state chips, carry hint, reset hint, death toast + fade, end card.
    /// The hierarchy is built once by <see cref="BuildHierarchy"/> (editor builder, saved in HUD.prefab);
    /// at runtime this component only drives it. Legacy Text with the built-in font, no TMP needed.
    /// </summary>
    public class StateHud : MonoBehaviour
    {
        static readonly Color Panel = new Color(0.169f, 0.204f, 0.251f, 0.92f); // M_Trim #2B3440
        static readonly Color Ink = new Color(0.047f, 0.063f, 0.086f, 1f);      // #0C1016
        static readonly Color Paper = new Color(0.851f, 0.871f, 0.894f, 1f);    // #D9DEE4
        static readonly Color ChipText = new Color(0.902f, 0.922f, 0.941f, 1f);  // #E6EBF0
        static readonly Color Alert = new Color(1f, 0.231f, 0.188f, 1f);        // #FF3B30

        [SerializeField] private RectTransform[] chips = new RectTransform[3];
        [SerializeField] private CanvasGroup[] chipGroups = new CanvasGroup[3];
        [SerializeField] private Ugui.Image[] chipFlash = new Ugui.Image[3];
        [SerializeField] private GameObject holdHint;
        [SerializeField] private CanvasGroup toastGroup;
        [SerializeField] private Ugui.Text toastText;
        [SerializeField] private Ugui.Image fade;
        [SerializeField] private CanvasGroup endCard;
        [SerializeField] private Ugui.Text endTime;
        [SerializeField] private float toastSeconds = 1.5f;

        /// <summary>Alpha of the two inactive chips (T37 P4: 0.35 was unreadable on bright walls).</summary>
        public const float InactiveAlpha = 0.55f;

        private PlayerStateMachine _machine;
        private PlayerRespawn _respawn;
        private PlayerCarry _carry;
        private LevelExit _exit;
        private float _nextExitSearch;
        private Coroutine _toast, _fade;
        private readonly float[] _shake = new float[3];

        // ------------------------------------------------------------ runtime
        private void Start() { Bind(); Refresh(true); }

        private void Bind()
        {
            if (_machine != null) return;
            _machine = FindFirstObjectByType<PlayerStateMachine>();
            if (_machine == null) return;
            _respawn = _machine.GetComponent<PlayerRespawn>();
            _carry = _machine.GetComponent<PlayerCarry>();
            _machine.SwitchRefused += OnRefused;
            if (_respawn != null) { _respawn.Died += OnDied; _respawn.Respawned += OnRespawned; }
        }

        private void OnDestroy()
        {
            if (_machine != null) _machine.SwitchRefused -= OnRefused;
            if (_respawn != null) { _respawn.Died -= OnDied; _respawn.Respawned -= OnRespawned; }
            if (_exit != null) _exit.Reached -= OnReached;
        }

        private void Update()
        {
            Bind();
            if (_exit == null && Time.unscaledTime >= _nextExitSearch)
            {
                _nextExitSearch = Time.unscaledTime + 0.5f;
                _exit = FindFirstObjectByType<LevelExit>();
                if (_exit != null) { if (_exit.Escaped) OnReached(); else _exit.Reached += OnReached; }
            }
            Refresh(false);
        }

        private void Refresh(bool snap)
        {
            if (_machine == null) return;
            int cur = (int)_machine.CurrentState;
            float k = snap ? 1f : 1f - Mathf.Exp(-18f * Time.unscaledDeltaTime);
            for (int i = 0; i < 3; i++)
            {
                bool on = i == cur;
                chipGroups[i].alpha = Mathf.Lerp(chipGroups[i].alpha, on ? 1f : InactiveAlpha, k);
                float s = Mathf.Lerp(chips[i].localScale.x, on ? 1.15f : 1f, k);
                chips[i].localScale = new Vector3(s, s, 1f);
                _shake[i] = Mathf.Max(0f, _shake[i] - Time.unscaledDeltaTime);
                float sh = _shake[i] > 0f ? Mathf.Sin(_shake[i] * 90f) * 8f * (_shake[i] / 0.3f) : 0f;
                chips[i].anchoredPosition = new Vector2(ChipX(i) + sh, 0f);
                var c = chipFlash[i].color; c.a = Mathf.Clamp01(_shake[i] / 0.3f); chipFlash[i].color = c;
                if (_shake[i] > 0f) chipGroups[i].alpha = Mathf.Max(chipGroups[i].alpha, 0.75f);
            }
            holdHint.SetActive(_carry != null && _carry.IsHolding);
        }

        private void OnRefused(MatterState target) { _shake[(int)target] = 0.3f; }

        private void OnDied(string message)
        {
            toastText.text = string.IsNullOrEmpty(message) ? "SYSTEM FAULT" : message;
            if (_toast != null) StopCoroutine(_toast);
            _toast = StartCoroutine(ToastRoutine());
            FadeTo(0.85f, 0.35f);
        }

        private void OnRespawned() { FadeTo(0f, 0.4f); }

        private void OnReached()
        {
            float t = Time.timeSinceLevelLoad;
            endTime.text = $"TIME  {(int)(t / 60f):00}:{(int)(t % 60f):00}";
            StartCoroutine(Alpha(endCard, 1f, 0.6f));
        }

        private IEnumerator ToastRoutine()
        {
            toastGroup.alpha = 1f;
            yield return new WaitForSecondsRealtime(toastSeconds - 0.3f);
            yield return Alpha(toastGroup, 0f, 0.3f);
        }

        private void FadeTo(float a, float t)
        {
            if (_fade != null) StopCoroutine(_fade);
            _fade = StartCoroutine(FadeRoutine(a, t));
        }

        private IEnumerator FadeRoutine(float a, float t)
        {
            float from = fade.color.a, e = 0f;
            while (e < t)
            {
                e += Time.unscaledDeltaTime;
                var c = fade.color; c.a = Mathf.Lerp(from, a, e / t); fade.color = c;
                yield return null;
            }
            var f = fade.color; f.a = a; fade.color = f;
        }

        private static IEnumerator Alpha(CanvasGroup g, float a, float t)
        {
            float from = g.alpha, e = 0f;
            while (e < t) { e += Time.unscaledDeltaTime; g.alpha = Mathf.Lerp(from, a, e / t); yield return null; }
            g.alpha = a;
        }

        // E1: compact bottom-left group (75 % of the old size): 112 x 46 chips, 8 reference px apart.
        const float ChipW = 112f, ChipH = 46f, ChipGap = 8f;
        private static float ChipX(int i) => (i - 1) * (ChipW + ChipGap);

        // ------------------------------------------------------------ construction
        /// <summary>Builds the whole HUD under <paramref name="root"/> (editor builder only).</summary>
        public static StateHud BuildHierarchy(GameObject root)
        {
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            var scaler = root.AddComponent<Ugui.CanvasScaler>();
            scaler.uiScaleMode = Ugui.CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = Ugui.CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            var hud = root.AddComponent<StateHud>();

            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var colors = new[] { StateTransitionFx.SolidColor, StateTransitionFx.LiquidColor, StateTransitionFx.GasColor };
            var names = new[] { "1  SOLID", "2  LIQUID", "3  GAS" };
            var mid = new Vector2(0.5f, 0.5f);
            var top = new Vector2(0.5f, 1f);

            // E1: bottom-left chip group, 75 % of the old size, clear of the playfield (the camera now keeps the player
            // just below the vertical centre). T37 P4 readability kept: dark backplate (#0C1016 at 60 %), outlined labels.
            // The backplate is a sibling drawn before the row (not a child), so the chips stay the row's first three children.
            var bl = Vector2.zero;
            float rowW = ChipW * 3f + ChipGap * 2f;
            var plate = Rect("ChipBackplate", root.transform, bl, bl, bl, new Vector2(20, 18), new Vector2(rowW + 16f, ChipH + 16f));
            Img(plate.gameObject, new Color(Ink.r, Ink.g, Ink.b, 0.6f));
            var row = Rect("Chips", root.transform, bl, bl, bl, new Vector2(28, 26), new Vector2(rowW, ChipH));
            hud.chips = new RectTransform[3]; hud.chipGroups = new CanvasGroup[3]; hud.chipFlash = new Ugui.Image[3];
            for (int i = 0; i < 3; i++)
            {
                var chip = Rect("Chip_" + names[i].Substring(3), row, mid, mid, mid, new Vector2(ChipX(i), 0), new Vector2(ChipW, ChipH));
                Img(chip.gameObject, Panel);
                var flash = Rect("Refuse", chip, Vector2.zero, Vector2.one, mid, Vector2.zero, Vector2.zero);
                flash.offsetMin = new Vector2(-3, -3); flash.offsetMax = new Vector2(3, 3);
                var fi = Img(flash.gameObject, new Color(Alert.r, Alert.g, Alert.b, 0f));
                var fill = Rect("Fill", chip, Vector2.zero, Vector2.one, mid, Vector2.zero, Vector2.zero);
                fill.offsetMin = new Vector2(3, 3); fill.offsetMax = new Vector2(-3, -3);
                Img(fill.gameObject, colors[i]);
                var label = Txt("Label", fill, font, names[i], 20, FontStyle.Bold, ChipText, TextAnchor.MiddleCenter);
                var outline = label.gameObject.AddComponent<Ugui.Outline>();
                outline.effectColor = new Color(Ink.r, Ink.g, Ink.b, 0.9f); outline.effectDistance = new Vector2(1f, -1f);
                hud.chips[i] = chip; hud.chipFlash[i] = fi;
                hud.chipGroups[i] = chip.gameObject.AddComponent<CanvasGroup>();
            }

            // hold hint just above the chip group (left aligned with it, never over the chips)
            var hint = Rect("HoldHint", root.transform, bl, bl, bl, new Vector2(20, 92), new Vector2(240, 34));
            Img(hint.gameObject, Panel);
            Txt("Text", hint, font, "E  drop      Q  use", 20, FontStyle.Normal, Paper, TextAnchor.MiddleCenter);
            hud.holdHint = hint.gameObject; hint.gameObject.SetActive(false);

            // reset hint bottom right (75 % size)
            var br = new Vector2(1f, 0f);
            var reset = Rect("ResetHint", root.transform, br, br, br, new Vector2(-24, 24), new Vector2(160, 32));
            Img(reset.gameObject, Panel);
            Txt("Text", reset, font, "R  reset room", 17, FontStyle.Normal, Paper, TextAnchor.MiddleCenter);
            reset.gameObject.AddComponent<CanvasGroup>().alpha = 0.5f;

            // death fade
            var fadeRt = Rect("DeathFade", root.transform, Vector2.zero, Vector2.one, mid, Vector2.zero, Vector2.zero);
            hud.fade = Img(fadeRt.gameObject, new Color(Ink.r, Ink.g, Ink.b, 0f));

            // toast top centre
            var toast = Rect("DeathToast", root.transform, top, top, top, new Vector2(0, -56), new Vector2(480, 76));
            Img(toast.gameObject, Panel);
            var rim = Rect("Rim", toast, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(0, 5));
            Img(rim.gameObject, Alert);
            hud.toastText = Txt("Text", toast, font, "", 38, FontStyle.Bold, Paper, TextAnchor.MiddleCenter);
            hud.toastGroup = toast.gameObject.AddComponent<CanvasGroup>(); hud.toastGroup.alpha = 0f;

            // end card
            var card = Rect("EndCard", root.transform, mid, mid, mid, Vector2.zero, new Vector2(720, 240));
            Img(card.gameObject, Panel);
            var cardRim = Rect("Rim", card, new Vector2(0, 1), Vector2.one, new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0, 6));
            Img(cardRim.gameObject, new Color(0.302f, 1f, 0.604f, 1f)); // signal-on green
            var title = Txt("Title", card, font, "WING A CLEARED", 64, FontStyle.Bold, Paper, TextAnchor.MiddleCenter);
            title.rectTransform.anchorMin = new Vector2(0, 0.45f); title.rectTransform.anchorMax = new Vector2(1, 0.9f);
            hud.endTime = Txt("Time", card, font, "TIME  00:00", 36, FontStyle.Normal, new Color(0.62f, 0.91f, 1f), TextAnchor.MiddleCenter);
            hud.endTime.rectTransform.anchorMin = new Vector2(0, 0.1f); hud.endTime.rectTransform.anchorMax = new Vector2(1, 0.45f);
            hud.endCard = card.gameObject.AddComponent<CanvasGroup>(); hud.endCard.alpha = 0f;
            return hud;
        }

        static RectTransform Rect(string name, Transform parent, Vector2 amin, Vector2 amax, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = amin; rt.anchorMax = amax; rt.pivot = pivot;
            rt.anchoredPosition = pos; rt.sizeDelta = size;
            return rt;
        }

        static Ugui.Image Img(GameObject go, Color c)
        {
            var i = go.GetComponent<Ugui.Image>();
            if (i == null) i = go.AddComponent<Ugui.Image>();
            i.color = c; i.raycastTarget = false;
            return i;
        }

        static Ugui.Text Txt(string name, Transform parent, Font font, string s, int size, FontStyle style, Color c, TextAnchor anchor)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<Ugui.Text>();
            t.font = font; t.text = s; t.fontSize = size; t.fontStyle = style; t.color = c;
            t.alignment = anchor; t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow;
            var rt = t.rectTransform;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
            return t;
        }
    }
}
