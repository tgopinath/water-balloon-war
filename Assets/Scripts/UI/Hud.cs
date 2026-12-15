using WaterBalloonWar.Gameplay;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace WaterBalloonWar.UI
{
    /// <summary>
    /// Builds the in-match HUD at runtime (safe-area aware): team scoreboard with the clock, balloons in hand,
    /// super-bucket alert, countdown, soaked / result banners with "Play again", and touch controls
    /// (joystick left, THROW (hold) + DODGE right).
    /// </summary>
    public class Hud : MonoBehaviour
    {
        public Sprite RoundSprite; // optional; a plain circle is generated if missing

        Text _alive, _centre, _sub, _blueScore, _redScore, _clock, _bucketNote;
        Image[] _ammo; Image _bucketIcon, _dodgeFill;
        GameObject _results, _controls;
        Font _font;

        static readonly Color Ink = new(0.13f, 0.12f, 0.2f);
        static readonly Color Gold = new(0.97f, 0.77f, 0.19f);

        void Start()
        {
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (RoundSprite == null) RoundSprite = MakeCircle();
            if (FindAnyObjectByType<EventSystem>() == null)
                new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));

            var canvasGo = new GameObject("HUD", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasGo.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = 1f;

            var safe = Rect("Safe", canvasGo.transform);
            ApplySafeArea(safe);

            _alive = Label(safe, "Alive", 40, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(40, -30), new Vector2(600, 70));
            // scoreboard (top centre): BLUE n  m:ss  n RED
            var board = Rect("Scoreboard", safe); board.anchorMin = board.anchorMax = new Vector2(0.5f, 1); board.pivot = new Vector2(0.5f, 1);
            board.anchoredPosition = new Vector2(0, -20); board.sizeDelta = new Vector2(760, 120);
            var bb = Rect("Blue", board); bb.anchorMin = new Vector2(0, 0); bb.anchorMax = new Vector2(0.36f, 1); bb.offsetMin = bb.offsetMax = Vector2.zero;
            bb.gameObject.AddComponent<Image>().color = WaterBalloonWar.Gameplay.ParkLayout.TeamColours[0];
            var rb = Rect("Red", board); rb.anchorMin = new Vector2(0.64f, 0); rb.anchorMax = new Vector2(1, 1); rb.offsetMin = rb.offsetMax = Vector2.zero;
            rb.gameObject.AddComponent<Image>().color = WaterBalloonWar.Gameplay.ParkLayout.TeamColours[1];
            var mid = Rect("Clock", board); mid.anchorMin = new Vector2(0.36f, 0.1f); mid.anchorMax = new Vector2(0.64f, 0.9f); mid.offsetMin = mid.offsetMax = Vector2.zero;
            mid.gameObject.AddComponent<Image>().color = new Color(1, 1, 1, 0.92f);
            _blueScore = Label(bb, "Score", 76, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(270, 120));
            _redScore = Label(rb, "Score", 76, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(270, 120));
            _clock = Label(mid, "Time", 52, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(210, 96));
            _clock.color = Ink; _clock.GetComponent<Outline>().enabled = false;
            _bucketNote = Label(safe, "Bucket", 44, TextAnchor.MiddleCenter, new Vector2(0.5f, 1), new Vector2(0, -175), new Vector2(1200, 70));
            _bucketNote.color = Gold;
            _centre = Label(safe, "Centre", 160, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.62f), Vector2.zero, new Vector2(1600, 220));
            _sub = Label(safe, "Sub", 56, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1400, 90));

            // touch controls
            _controls = Rect("Controls", safe).gameObject;
            var stickArea = Rect("StickArea", _controls.transform);
            stickArea.anchorMin = Vector2.zero; stickArea.anchorMax = new Vector2(0.45f, 0.75f); stickArea.offsetMin = stickArea.offsetMax = Vector2.zero;
            stickArea.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, 0);
            var stickBase = Circle(stickArea, "Base", 220, new Color(1, 1, 1, 0.25f));
            var knob = Circle(stickBase, "Knob", 110, new Color(1, 1, 1, 0.75f));
            var joy = stickArea.gameObject.AddComponent<VirtualJoystick>(); joy.Base = stickBase; joy.Knob = knob;
            stickBase.gameObject.SetActive(false);

            Button(_controls.transform, "THROW", new Vector2(-170, 190), 250, new Color(0.25f, 0.66f, 0.96f), false);
            var dodge = Button(_controls.transform, "DODGE", new Vector2(-400, 110), 170, new Color(0.98f, 0.78f, 0.3f), true);
            var cd = Circle(dodge, "Cooldown", 170, new Color(0, 0, 0, 0.35f)); cd.SetAsFirstSibling(); _dodgeFill = cd.GetComponent<Image>();
            _dodgeFill.type = Image.Type.Filled; _dodgeFill.fillMethod = Image.FillMethod.Radial360; _dodgeFill.raycastTarget = false;
            // balloons in hand: a row of balloons above THROW (a golden bucket replaces them when carrying the super bucket)
            _ammo = new Image[WaterBalloonWar.Gameplay.ParkLayout.MaxAmmo];
            for (int i = 0; i < _ammo.Length; i++)
            {
                var a = Circle(_controls.transform, "Balloon" + i, 52, Color.white);
                a.anchorMin = a.anchorMax = new Vector2(1, 0); a.anchoredPosition = new Vector2(-260 + i * 60, 350); a.sizeDelta = new Vector2(48, 58);
                _ammo[i] = a.GetComponent<Image>(); _ammo[i].raycastTarget = false;
            }
            var bi = Circle(_controls.transform, "Bucket", 90, Gold); bi.anchorMin = bi.anchorMax = new Vector2(1, 0); bi.anchoredPosition = new Vector2(-170, 360);
            _bucketIcon = bi.GetComponent<Image>(); _bucketIcon.raycastTarget = false;
            var bl = Label(bi, "Label", 26, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(120, 90)); bl.text = "BUCKET";

            // results banner
            _results = Rect("Results", safe).gameObject;
            var again = Circle(_results.transform, "PlayAgain", 0, Gold);
            again.anchorMin = again.anchorMax = new Vector2(0.5f, 0.3f); again.sizeDelta = new Vector2(420, 120);
            again.GetComponent<Image>().sprite = null;
            var b = again.gameObject.AddComponent<Button>();
            b.onClick.AddListener(WaterBalloonWar.Audio.GameAudio.Click);
            b.onClick.AddListener(() => MatchManager.Instance.RequestRestart());
            var t = Label(again, "Label", 56, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(420, 120));
            t.text = "PLAY AGAIN"; t.color = Ink; t.GetComponent<Outline>().enabled = false;
            _results.SetActive(false);

            // leave (top-right): back to the title screen
            var leave = Circle(safe, "Leave", 0, new Color(1, 1, 1, 0.85f));
            leave.anchorMin = leave.anchorMax = new Vector2(1, 1); leave.pivot = new Vector2(1, 1);
            leave.anchoredPosition = new Vector2(-30, -30); leave.sizeDelta = new Vector2(200, 80);
            leave.GetComponent<Image>().sprite = null;
            var lb = leave.gameObject.AddComponent<Button>();
            lb.onClick.AddListener(WaterBalloonWar.Audio.GameAudio.Click);
            lb.onClick.AddListener(WaterBalloonWar.Net.NetSession.Leave);
            var lt = Label(leave, "Label", 36, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(200, 80));
            lt.text = "LEAVE"; lt.color = Ink; lt.GetComponent<Outline>().enabled = false;
        }

        void Update()
        {
            var m = MatchManager.Instance;
            if (m == null || _alive == null || !m.IsReady) return;
            var me = m.Player;
            int t = Mathf.CeilToInt(m.TimeLeft);
            _blueScore.text = m.ScoreBlue.ToString(); _redScore.text = m.ScoreRed.ToString();
            _clock.text = m.State == MatchManager.Phase.Waiting ? "--:--" : $"{t / 60}:{t % 60:00}";
            _alive.text = me != null ? $"You: {WaterBalloonWar.Gameplay.ParkLayout.TeamNames[me.Team]}" : "";
            if (me != null) _alive.color = Color.Lerp(WaterBalloonWar.Gameplay.ParkLayout.TeamColours[me.Team], Color.white, 0.35f);
            _bucketNote.text = m.BucketUp && m.State == MatchManager.Phase.Playing ? "SUPER BUCKET on the slide tower!" : "";
            if (me != null)
            {
                Color team = WaterBalloonWar.Gameplay.ParkLayout.TeamColours[me.Team];
                for (int i = 0; i < _ammo.Length; i++)
                {
                    bool have = i < me.AmmoCount;
                    _ammo[i].gameObject.SetActive(!me.S.HasBucket);
                    _ammo[i].color = have ? team : new Color(1, 1, 1, 0.25f);
                }
                _bucketIcon.gameObject.SetActive(me.S.HasBucket);
                _dodgeFill.fillAmount = Mathf.Clamp01(me.S.DodgeCooldown / me.DodgeCooldownSeconds);
            }
            switch (m.State)
            {
                case MatchManager.Phase.Waiting:
                    _centre.text = $"{m.HumanCount}/6"; _centre.color = Color.white;
                    _sub.text = $"Waiting for players… starting in {Mathf.CeilToInt(m.CountdownLeft)}  (bots fill empty spots)";
                    _results.SetActive(false); _controls.SetActive(false);
                    break;
                case MatchManager.Phase.Countdown:
                    _centre.text = Mathf.CeilToInt(Mathf.Max(0.01f, m.CountdownLeft)).ToString();
                    _centre.color = me != null ? Color.Lerp(WaterBalloonWar.Gameplay.ParkLayout.TeamColours[me.Team], Color.white, 0.3f) : Color.white;
                    _sub.text = me != null ? $"You're on {WaterBalloonWar.Gameplay.ParkLayout.TeamNames[me.Team]} — soak the other team! First to {m.TargetScore} wins" : "";
                    _results.SetActive(false); _controls.SetActive(true);
                    break;
                case MatchManager.Phase.Playing:
                    bool soaked = me != null && me.IsSoaked;
                    _centre.text = soaked ? "SOAKED!" : me != null && me.AmmoCount == 0 && !me.S.HasBucket ? "" : "";
                    _centre.color = new Color(0.6f, 0.9f, 1f);
                    _sub.text = soaked ? $"Back in {Mathf.CeilToInt(me.S.Soaked)}…"
                              : me != null && me.AmmoCount == 0 && !me.S.HasBucket ? "Out of balloons — refill at your station or wade in the pool"
                              : me != null && me.S.HasBucket ? "SUPER BUCKET! Throw it at a group" : "";
                    _controls.SetActive(true);
                    break;
                case MatchManager.Phase.Results:
                    _centre.text = m.IsDraw ? "DRAW!" : $"{WaterBalloonWar.Gameplay.ParkLayout.TeamNames[m.WinnerTeam]} WINS!";
                    _centre.color = m.IsDraw ? Color.white : Color.Lerp(WaterBalloonWar.Gameplay.ParkLayout.TeamColours[m.WinnerTeam], Color.white, 0.25f);
                    _sub.text = (m.IsDraw ? "Nobody stayed dry" : m.LocalWon ? "Your team won" : "Your team lost")
                        + $"   ·   {m.ScoreBlue} : {m.ScoreRed}"
                        + (m.TopScorer != null ? $"   ·   Top splasher: {m.TopScorer.DisplayName} ({m.TopScorer.S.SoakedOthers})" : "")
                        + (m.Runner.IsSinglePlayer ? "" : $"   ·   next round in {Mathf.CeilToInt(m.CountdownLeft)}");
                    _results.SetActive(m.IsHost); _controls.SetActive(false);
                    break;
            }
        }

        RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform; rt.SetParent(parent, false);
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
            return rt;
        }

        Text Label(Transform parent, string name, int size, TextAnchor align, Vector2 anchor, Vector2 pos, Vector2 box)
        {
            var rt = Rect(name, parent);
            rt.anchorMin = rt.anchorMax = anchor; rt.pivot = new Vector2(anchor.x == 0 ? 0 : 0.5f, anchor.y == 1 ? 1 : 0.5f);
            rt.anchoredPosition = pos; rt.sizeDelta = box;
            var t = rt.gameObject.AddComponent<Text>();
            t.font = _font; t.fontSize = size; t.alignment = align; t.fontStyle = FontStyle.Bold; t.color = Color.white;
            t.raycastTarget = false; t.horizontalOverflow = HorizontalWrapMode.Overflow;
            var o = rt.gameObject.AddComponent<Outline>(); o.effectColor = Ink; o.effectDistance = new Vector2(4, -4);
            return t;
        }

        RectTransform Circle(Transform parent, string name, float size, Color c)
        {
            var rt = Rect(name, parent);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f); rt.sizeDelta = new Vector2(size, size);
            var img = rt.gameObject.AddComponent<Image>(); img.sprite = RoundSprite; img.color = c;
            return rt;
        }

        RectTransform Button(Transform parent, string label, Vector2 pos, float size, Color c, bool jump)
        {
            var rt = Circle(parent, label, size, c);
            rt.anchorMin = rt.anchorMax = new Vector2(1, 0); rt.anchoredPosition = pos;
            rt.gameObject.AddComponent<ActionButton>().IsJump = jump;
            var t = Label(rt, "Label", (int)(size * 0.2f), TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(size, size));
            t.text = label;
            return rt;
        }

        static void ApplySafeArea(RectTransform rt)
        {
            Rect s = Screen.safeArea;
            rt.anchorMin = new Vector2(s.xMin / Screen.width, s.yMin / Screen.height);
            rt.anchorMax = new Vector2(s.xMax / Screen.width, s.yMax / Screen.height);
        }

        static Sprite MakeCircle()
        {
            const int n = 128;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n / 2f, n / 2f));
                    byte a = (byte)(Mathf.Clamp01(n / 2f - d) * 255);
                    px[y * n + x] = new Color32(255, 255, 255, a);
                }
            tex.SetPixels32(px); tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
        }
    }
}
