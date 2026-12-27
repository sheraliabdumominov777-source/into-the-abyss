using System;
using System.Collections.Generic;
using System.Linq;
using IntoTheAbyss.Characters;
using IntoTheAbyss.Net;
using UnityEngine;
using UnityEngine.UI;

namespace IntoTheAbyss.UI
{
    /// <summary>
    /// The main menu: Play (solo), Multiplayer (host / join / LAN list -> lobby), Settings, Credits, Quit.
    /// Built from code over the 3D menu scene (<see cref="MenuScene"/>), in the look of the concept picture:
    /// grey riveted plates down the left, the lit one yellow.
    /// </summary>
    public class MainMenu : MonoBehaviour
    {
        Canvas canvas;
        RectTransform root, mainPanel, current;
        readonly List<PlateButton> mainButtons = new List<PlateButton>();
        NetSession S => NetSession.I;

        // panels that refresh themselves
        Action refresh;
        float nextRefresh;

        // the diver preview follows the colour choice
        public static event Action<int> VariantChanged;

        void Start()
        {
            NetSession.Ensure();
            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            canvas = UIKit.Canvas("Main Menu", 10);
            root = (RectTransform)canvas.transform;
            Decor();
            BuildMain();
            ShowMain();
            if (S.Mode == NetMode.Host || S.Mode == NetMode.Client) ShowLobby();       // back from a match: still together
            AutoTest.Begin(this);
        }

        void Update()
        {
            if (!string.IsNullOrEmpty(NetSession.PendingError)) { string e = NetSession.PendingError; NetSession.PendingError = null; ShowError(e); }
            if (refresh != null && Time.unscaledTime >= nextRefresh) { nextRefresh = Time.unscaledTime + 0.25f; refresh(); }
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame && current != null && current != mainPanel && !(S.Networked && current.name == "Lobby")) ShowMain();
        }

        // ================================================================== look
        void Decor()
        {
            // darker left side behind the buttons, a vignette, light rays and bubbles
            var shade = UIKit.Rect(root, "Left Shade", new Vector2(0, 0), new Vector2(0.55f, 1), Vector2.zero, Vector2.zero);
            shade.offsetMin = shade.offsetMax = Vector2.zero;
            var si = UIKit.Image(shade, UIKit.Sprite("left_shade")); si.preserveAspect = false; si.color = new Color(1, 1, 1, 0.85f);
            var vig = UIKit.Stretch(root, "Vignette");
            var vi = UIKit.Image(vig, UIKit.Sprite("vignette")); vi.preserveAspect = false;
            root.gameObject.AddComponent<MenuBubbles>();
            var title = UIKit.TopLeft(root, "Title", 60, 30, 420, 232);
            UIKit.Image(title, UIKit.Sprite("title"));
            var ver = UIKit.Label(root, $"v{Application.version}", 0, 0, 200, 30, 18, new Color(0.6f, 0.75f, 0.8f, 0.6f), TextAnchor.LowerLeft);
            ver.rectTransform.anchorMin = ver.rectTransform.anchorMax = ver.rectTransform.pivot = Vector2.zero;
            ver.rectTransform.anchoredPosition = new Vector2(20, 14);
        }

        // ================================================================== main buttons
        void BuildMain()
        {
            mainPanel = UIKit.TopLeft(root, "Main", 0, 0, 700, 1080);
            string[] kinds = { "play", "people", "gear", "book", "power" };
            Action[] acts = { ShowSolo, ShowMultiplayer, ShowSettings, ShowCredits, Quit };
            for (int i = 0; i < kinds.Length; i++)
            {
                int k = i;
                var b = UIKit.PictureButton(mainPanel, kinds[i], 66, 318 + i * 114, 476, 92, acts[i]);
                b.onHover = () => Select(k);
                mainButtons.Add(b);
            }
            Select(0);
        }

        void Select(int i)
        {
            for (int k = 0; k < mainButtons.Count; k++) { mainButtons[k].selected = k == i; mainButtons[k].Refresh(); }
        }

        void Show(RectTransform panel, Action refreshFn = null)
        {
            if (current && current != mainPanel) Destroy(current.gameObject);
            mainPanel.gameObject.SetActive(panel == mainPanel);
            current = panel;
            refresh = refreshFn;
            nextRefresh = 0f;
            if (S != null && panel.name != "Multiplayer") S.StopLanSearch();
        }

        void ShowMain() => Show(mainPanel);

        /// <summary>A dark riveted panel on the left with a heading and a back button.</summary>
        RectTransform Page(string name, string heading, float h = 640, bool back = true)
        {
            var p = UIKit.Panel(root, name, 60, 290, 760, h);
            UIKit.Label(p, heading, 36, 22, 600, 50, 40, UIKit.Gold);
            if (back) UIKit.Button(p, "BACK", 760 - 36 - 170, h - 36 - 64, 170, 64, ShowMain, false, 28, "back");
            Show(p);
            return p;
        }

        // ================================================================== profile (name + colour) used by solo and multiplayer
        float Profile(RectTransform p, float y)
        {
            UIKit.Label(p, "DIVER NAME", 36, y, 240, 40, 24, UIKit.Muted);
            UIKit.Field(p, GameSettings.PlayerName, 230, y - 4, 330, 52, 16, v =>
            {
                GameSettings.PlayerName = v;
                if (S.Networked && !S.Connecting) S.SetProfile(v, GameSettings.Variant, S.Local?.ready ?? false);
            });
            y += 70;
            UIKit.Label(p, "SUIT COLOUR", 36, y, 240, 40, 24, UIKit.Muted);
            var frames = new List<Image>();
            for (int i = 0; i < DiverAppearance.Palettes.Length; i++)
            {
                int v = i;
                UIKit.Swatch(p, DiverAppearance.Palettes[i].suit, 230 + i * 66, y - 8, 56, () =>
                {
                    GameSettings.Variant = v;
                    VariantChanged?.Invoke(v);
                    for (int k = 0; k < frames.Count; k++) frames[k].sprite = UIKit.Sprite(k == v ? "plate_yellow" : "plate_dark");
                    if (S.Networked) S.SetProfile(GameSettings.PlayerName, v, S.Local?.ready ?? false);
                }, out var frame);
                frames.Add(frame);
            }
            for (int k = 0; k < frames.Count; k++) frames[k].sprite = UIKit.Sprite(k == GameSettings.Variant ? "plate_yellow" : "plate_dark");
            VariantChanged?.Invoke(GameSettings.Variant);
            return y + 76;
        }

        float GoalPicker(RectTransform p, float y, bool editable, Func<int> get, Action<int> set)
        {
            UIKit.Label(p, "CONTRACT", 36, y, 240, 40, 24, UIKit.Muted);
            var buttons = new List<PlateButton>();
            for (int i = 0; i < NetSession.Goals.Length; i++)
            {
                int g = i;
                var b = UIKit.Button(p, $"{NetSession.GoalNames[i].ToUpper()}  {NetSession.Goals[i]}", 230 + i * 168, y - 8, 160, 54, () => { if (editable) set(g); }, false, 22);
                buttons.Add(b);
            }
            void Mark() { for (int i = 0; i < buttons.Count; i++) { buttons[i].alwaysYellow = i == get(); buttons[i].Interactable = editable || i == get(); buttons[i].Refresh(); } }
            Mark();
            refreshExtras += Mark;
            UIKit.Label(p, "Hunt sea monsters as a crew until the bounty is reached. Lose the submarine and the expedition fails.", 36, y + 52, 690, 50, 20, UIKit.Muted);
            return y + 110;
        }

        Action refreshExtras;

        // ================================================================== play (solo)
        int soloGoal = 1;

        void ShowSolo()
        {
            refreshExtras = null;
            var p = Page("Solo", "SOLO EXPEDITION", 520);
            float y = Profile(p, 100);
            y = GoalPicker(p, y, true, () => soloGoal, g => soloGoal = g);
            UIKit.Button(p, "DIVE IN", 36, 520 - 36 - 64, 260, 64, () => S.StartSolo(soloGoal), true, 30, "play");
            refresh = () => refreshExtras?.Invoke();
        }

        // ================================================================== multiplayer
        InputField ipField;

        void ShowMultiplayer()
        {
            refreshExtras = null;
            var p = Page("Multiplayer", "MULTIPLAYER", 760);
            float y = Profile(p, 100);
            UIKit.Label(p, "Play on this network or use an online room for up to four divers.", 36, y - 6, 690, 50, 20, UIKit.Muted);
            y += 50;
            UIKit.Button(p, "HOST LAN", 36, y, 304, 64, () => { if (S.Host()) ShowLobby(); }, false, 28, "host");
            UIKit.Button(p, "ONLINE ROOMS", 358, y, 366, 64, ShowOnline, true, 26, "people");
            y += 90;
            UIKit.Label(p, "JOIN BY ADDRESS", 36, y, 300, 40, 24, UIKit.Muted);
            ipField = UIKit.Field(p, PlayerPrefs.GetString("ita.lastip", "127.0.0.1"), 260, y - 6, 300, 52, 40);
            UIKit.Button(p, "JOIN", 580, y - 8, 144, 56, () => Join(ipField.text), false, 26, "join");
            y += 74;
            UIKit.Label(p, "GAMES ON YOUR NETWORK", 36, y, 400, 40, 24, UIKit.Muted);
            var list = UIKit.TopLeft(p, "LAN List", 36, y + 40, 690, 170);
            refresh = () => RefreshLan(list);
        }

        void ShowOnline()
        {
            var p = Page("Online", "ONLINE ROOMS", 636, false);
            UIKit.Label(p, "Use the same relay server as your crew. Create a room or enter the host's code to join.",36,90,690,64,22,UIKit.Muted);
            UIKit.Label(p, "RELAY SERVER",36,175,250,44,23,UIKit.Pale);
            var endpoint = UIKit.Field(p,PlayerPrefs.GetString("ita.relay",""),246,171,478,52,180);
            UIKit.Label(p, "Server name or address with optional port (default 7780)",36,233,690,32,19,UIKit.Muted);
            void Open(string code)
            {
                var address = endpoint.text.Trim();
                if (!S.OnlineRoom(address,code)) return;
                PlayerPrefs.SetString("ita.relay",address);
                ShowLobby();
            }
            UIKit.Button(p,"CREATE ROOM",36,286,688,64,()=>Open(null),true,27,"host");
            UIKit.Label(p,"ROOM CODE",36,396,200,44,23,UIKit.Pale);
            var codeField = UIKit.Field(p,"",246,390,270,56,10);
            UIKit.Button(p,"JOIN",532,390,192,56,()=>Open(codeField.text),false,26,"join");
            UIKit.Label(p, "Keep your room code private. It expires when the host leaves.",36,466,690,44,19,UIKit.Muted);
            UIKit.Button(p,"BACK",524,536,200,64,ShowMultiplayer,false,26,"back");
        }

        readonly List<GameObject> lanRows = new List<GameObject>();
        string lanKey = "";

        void RefreshLan(RectTransform list)
        {
            var games = S.SearchLan();
            string key = string.Join(";", games.Select(g => $"{g.address}|{g.name}|{g.players}"));
            if (key == lanKey && lanRows.Count > 0) return;
            lanKey = key;
            foreach (var r in lanRows) if (r) Destroy(r);
            lanRows.Clear();
            if (games.Count == 0)
            {
                var t = UIKit.Label(list, "Searching...  (no games found yet - ask a friend to press HOST LAN)", 0, 0, 690, 40, 20, UIKit.Muted);
                lanRows.Add(t.gameObject);
                return;
            }
            for (int i = 0; i < Mathf.Min(games.Count, 3); i++)
            {
                var g = games[i];
                bool full = g.players >= g.max, wrong = g.version != NetSession.Version;
                var row = UIKit.Button(list, $"{g.name}'s expedition   {g.players}/{g.max}   {g.address}{(wrong ? "   (other version)" : full ? "   (full)" : "")}", 0, i * 58, 690, 52, () => Join(g.address), false, 22, "join");
                row.Interactable = !full && !wrong;
                lanRows.Add(row.gameObject);
            }
        }

        void Join(string address)
        {
            PlayerPrefs.SetString("ita.lastip", address);
            S.Join(address);
            ShowLobby();
        }

        // ================================================================== lobby
        void ShowLobby()
        {
            refreshExtras = null;
            var p = Page("Lobby", "LOBBY", 800, false);
            var info = UIKit.Label(p, "", 36, 72, 690, 34, 22, UIKit.Muted);
            float y = 120;
            var rows = new List<(Image swatch, Text name, Text status)>();
            for (int i = 0; i < NetSession.MaxPlayers; i++)
            {
                var rt = UIKit.TopLeft(p, "Slot " + i, 36, y + i * 64, 688, 56);
                UIKit.Image(rt, UIKit.Sprite("field"), new Color(1, 1, 1, 0.9f), true);
                var sw = UIKit.Image(UIKit.TopLeft(rt, "Colour", 10, 10, 36, 36), null, Color.gray);
                var nm = UIKit.Label(rt, "", 62, 0, 380, 56, 28, UIKit.Pale);
                var st = UIKit.Label(rt, "", 430, 0, 240, 56, 24, UIKit.Muted, TextAnchor.MiddleRight);
                rows.Add((sw, nm, st));
            }
            y += NetSession.MaxPlayers * 64 + 16;
            y = Profile(p, y);
            y = GoalPicker(p, y, S.IsServer, () => S.GoalIndex, g => S.SetGoal(g));

            var start = UIKit.Button(p, "START", 36, 800 - 36 - 64, 230, 64, () => S.StartMatch(), true, 30, "play");
            var ready = UIKit.Button(p, "READY", 36, 800 - 36 - 64, 230, 64, () =>
            {
                var me = S.Local;
                if (me != null) S.SetProfile(GameSettings.PlayerName, GameSettings.Variant, !me.ready);
            }, false, 30, "check");
            UIKit.Button(p, "LEAVE", 760 - 36 - 190, 800 - 36 - 64, 190, 64, () => { S.Leave(); ShowMultiplayer(); }, false, 28, "back");
            var hint = UIKit.Label(p, "", 290, 800 - 36 - 64, 280, 64, 20, UIKit.Muted);

            refresh = () =>
            {
                refreshExtras?.Invoke();
                if (S.Mode == NetMode.Offline) { ShowMultiplayer(); return; }
                if (S.Online && S.IsServer)
                    info.text = S.Connecting ? "Creating online room..." : $"ROOM CODE    <color=#F7BB2A>{S.RoomCode}</color>       Share with your crew";
                else if (S.Connecting) info.text = $"Connecting to {S.HostAddress}...";
                else if (S.IsServer)
                {
                    var ips = NetUtil.LocalAddresses();
                    info.text = $"You are hosting.  Friends join with: <color=#F7BB2A>{(ips.Count > 0 ? string.Join("  /  ", ips) : "127.0.0.1")}</color>  (port {NetSession.Port})";
                }
                else info.text = $"Connected to {S.HostAddress}   ping {S.PingMs:0} ms";
                for (int i = 0; i < rows.Count; i++)
                {
                    var pl = i < S.Players.Count ? S.Players[i] : null;
                    if (pl == null) { rows[i].swatch.color = new Color(0.2f, 0.25f, 0.28f); rows[i].name.text = "<color=#5E6E74>Waiting for a diver...</color>"; rows[i].status.text = ""; continue; }
                    rows[i].swatch.color = DiverAppearance.Palettes[Mathf.Clamp(pl.variant, 0, 5)].suit;
                    rows[i].name.text = pl.name + (pl.id == S.LocalId ? "  <color=#8FA3A8>(you)</color>" : "");
                    rows[i].status.text = pl.isHost ? "<color=#F7BB2A>HOST</color>" : pl.ready ? "<color=#7BE08A>READY</color>" : "NOT READY";
                }
                bool host = S.IsServer;
                start.gameObject.SetActive(host);
                ready.gameObject.SetActive(!host);
                start.Interactable = host && !S.Connecting && S.EveryoneReady;
                var meP = S.Local;
                ready.SetLabel(meP != null && meP.ready ? "NOT READY" : "READY");
                ready.Interactable = !S.Connecting;
                hint.text = host ? (S.EveryoneReady ? (S.Players.Count < 2 ? "Start alone, or wait for friends." : "Everyone is ready!") : "Waiting for everyone to be ready...")
                                 : "The host starts the expedition.";
            };
        }

        // ================================================================== settings / credits
        void ShowSettings()
        {
            var p = Page("Settings", "SETTINGS", 560);
            SettingsBody(p, 100);
        }

        /// <summary>The settings controls (also used by the in-game pause menu).</summary>
        public static void SettingsBody(RectTransform p, float y)
        {
            UIKit.Label(p, "VOLUME", 36, y, 260, 40, 24, UIKit.Muted);
            UIKit.Slider(p, 300, y + 5, 400, 0f, 1f, GameSettings.Volume, v => GameSettings.Volume = v);
            y += 70;
            UIKit.Label(p, "MOUSE SENSITIVITY", 36, y, 260, 40, 24, UIKit.Muted);
            UIKit.Slider(p, 300, y + 5, 400, 0.2f, 3f, GameSettings.Sensitivity, v => GameSettings.Sensitivity = v);
            y += 70;
            UIKit.Label(p, "GRAPHICS", 36, y, 260, 40, 24, UIKit.Muted);
            PlateButton q = null;
            q = UIKit.Button(p, QualitySettings.names[GameSettings.Quality].ToUpper(), 300, y - 8, 260, 54, () =>
            {
                GameSettings.Quality = (GameSettings.Quality + 1) % QualitySettings.names.Length;
                q.SetLabel(QualitySettings.names[GameSettings.Quality].ToUpper());
            }, false, 24);
            y += 70;
            UIKit.Label(p, "SCREEN", 36, y, 260, 40, 24, UIKit.Muted);
            PlateButton f = null;
            f = UIKit.Button(p, GameSettings.Fullscreen ? "FULLSCREEN" : "WINDOWED", 300, y - 8, 260, 54, () =>
            {
                GameSettings.Fullscreen = !GameSettings.Fullscreen;
                f.SetLabel(GameSettings.Fullscreen ? "FULLSCREEN" : "WINDOWED");
            }, false, 24);
        }

        void ShowCredits()
        {
            var p = Page("Credits", "CREDITS", 640);
            UIKit.Label(p,
                "<b>INTO THE ABYSS</b>\n" +
                "A co-op underwater horror survival game for 1 to 4 divers.\n\n" +
                "<color=#F7BB2A>Design and direction</color>   Sherali\n" +
                "<color=#F7BB2A>Code, models, sound and menus</color>   made with Claude (Anthropic)\n" +
                "<color=#F7BB2A>Engine</color>   Unity 6 (URP), models built in Blender\n" +
                "<color=#F7BB2A>Networking</color>   plain C# TCP/UDP, host runs the world\n\n" +
                "Thanks for diving.",
                36, 90, 690, 420, 24, UIKit.Pale, TextAnchor.UpperLeft);
        }

        void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // ================================================================== errors
        void ShowError(string message)
        {
            var c = UIKit.Canvas("Error", 50);
            var dim = UIKit.Stretch(c.transform, "Dim");
            var di = UIKit.Image(dim, null, new Color(0, 0, 0, 0.6f)); di.raycastTarget = true;
            var p = UIKit.Rect(c.transform, "Popup", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(760, 330));
            UIKit.Image(p, UIKit.Sprite("panel"), null, true).raycastTarget = true;
            UIKit.Label(p, "CONNECTION PROBLEM", 36, 22, 690, 50, 36, UIKit.Danger);
            UIKit.Label(p, message, 36, 84, 690, 150, 24, UIKit.Pale, TextAnchor.UpperLeft);
            UIKit.Button(p, "OK", 760 - 36 - 160, 330 - 36 - 62, 160, 62, () => Destroy(c.gameObject), true, 28, "check");
            Debug.Log("[Menu] " + message);
            if (S != null && S.Mode == NetMode.Offline && current && current.name == "Lobby") ShowMultiplayer();
        }

        public void OpenLobby() => ShowLobby();
    }

    /// <summary>Bubbles drifting up the screen and slow light rays from the surface.</summary>
    public class MenuBubbles : MonoBehaviour
    {
        struct B { public RectTransform rt; public float speed, wobble, phase; }
        readonly List<B> bubbles = new List<B>();
        readonly List<(RectTransform rt, float phase)> rays = new List<(RectTransform, float)>();
        System.Random rnd = new System.Random(5);

        void Awake()
        {
            var parent = (RectTransform)transform;
            for (int i = 0; i < 6; i++)
            {
                var r = UIKit.Rect(parent, "Ray", new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(-200 + i * 150 + (float)rnd.NextDouble() * 80, 60), new Vector2(170 + i % 3 * 60, 1000), new Vector2(0.5f, 1));
                r.localRotation = Quaternion.Euler(0, 0, -12 + i * 5);
                var img = UIKit.Image(r, UIKit.Sprite("ray"), new Color(1, 1, 1, 0.08f + (i % 2) * 0.04f));
                img.preserveAspect = false;
                rays.Add((r, i * 1.7f));
            }
            for (int i = 0; i < 26; i++)
            {
                float s = 8 + (float)rnd.NextDouble() * 22;
                var rt = UIKit.Rect(parent, "Bubble", Vector2.zero, Vector2.zero, new Vector2(800 + (float)rnd.NextDouble() * 1100, (float)rnd.NextDouble() * 1100), new Vector2(s, s));
                UIKit.Image(rt, UIKit.Sprite("bubble"), new Color(1, 1, 1, 0.35f + (float)rnd.NextDouble() * 0.3f));
                bubbles.Add(new B { rt = rt, speed = 25 + (float)rnd.NextDouble() * 50, wobble = 6 + (float)rnd.NextDouble() * 12, phase = (float)rnd.NextDouble() * 6 });
            }
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime, t = Time.unscaledTime;
            foreach (var b in bubbles)
            {
                var p = b.rt.anchoredPosition;
                p.y += b.speed * dt;
                p.x += Mathf.Sin(t * 1.3f + b.phase) * b.wobble * dt;
                if (p.y > 1120) { p.y = -30; p.x = 800 + (float)rnd.NextDouble() * 1100; }
                b.rt.anchoredPosition = p;
            }
            foreach (var (rt, ph) in rays)
            {
                var img = rt.GetComponent<Image>();
                var c = img.color; c.a = 0.06f + 0.05f * (0.5f + 0.5f * Mathf.Sin(t * 0.4f + ph));
                img.color = c;
            }
        }
    }
}
