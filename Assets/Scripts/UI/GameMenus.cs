using System.Linq;
using IntoTheAbyss.Characters;
using IntoTheAbyss.Net;
using IntoTheAbyss.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace IntoTheAbyss.UI
{
    /// <summary>
    /// In-game screens: the contract bar and event feed (HUD), the scoreboard (hold Tab), the pause menu (Esc)
    /// and the results screen when the match ends.
    /// </summary>
    public class GameMenus : MonoBehaviour
    {
        NetGame game;
        NetSession S => NetSession.I;
        Canvas canvas;
        RectTransform pausePanel, resultsPanel;
        bool paused, resultsShown;
        float overSeen = -1f;
        Texture2D white;
        GUIStyle small, bold, big, right;

        public static bool Paused { get; private set; }

        void Start()
        {
            game = GetComponent<NetGame>();
            canvas = UIKit.Canvas("Game Menus", 20);
        }

        void OnDestroy()
        {
            Paused = false;
            InputGate.Blocked = false;
            Time.timeScale = 1f;
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (game && game.Over)
            {
                if (overSeen < 0f) overSeen = Time.unscaledTime;
                if (!resultsShown && Time.unscaledTime - overSeen > 2.5f) ShowResults();
            }
            if (kb != null && kb.escapeKey.wasPressedThisFrame && !resultsShown)
            {
                if (paused) Resume(); else Pause();
            }
            InputGate.Blocked = paused || resultsShown;
            Paused = paused;
        }

        // ================================================================== pause
        void Pause()
        {
            paused = true;
            bool solo = S == null || !S.Networked;
            if (solo) Time.timeScale = 0f;
            pausePanel = UIKit.Rect(canvas.transform, "Pause", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(760, 640));
            UIKit.Image(pausePanel, UIKit.Sprite("panel"), null, true).raycastTarget = true;
            UIKit.Label(pausePanel, "PAUSED", 36, 22, 500, 50, 42, UIKit.Gold);
            UIKit.Label(pausePanel, solo ? "The sea waits for you." : "The game keeps running for the other divers!", 36, 76, 690, 34, 22, UIKit.Muted);
            UIKit.Button(pausePanel, "RESUME", 36, 130, 330, 64, Resume, true, 30, "play");
            UIKit.Button(pausePanel, "LEAVE TO MENU", 36, 214, 330, 64, () => { Resume(); if (S != null) S.Leave(); }, false, 28, "back");
            UIKit.Button(pausePanel, "QUIT GAME", 36, 298, 330, 64, Quit, false, 28, "power");
            var settings = UIKit.TopLeft(pausePanel, "Settings", 0, 380, 760, 260);
            MainMenu.SettingsBody(settings, 0);
        }

        void Resume()
        {
            paused = false;
            Time.timeScale = 1f;
            if (pausePanel) Destroy(pausePanel.gameObject);
            InputGate.Blocked = resultsShown;
            if (!resultsShown) ThirdPersonCamera.LockCursor(true);
        }

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // ================================================================== results
        void ShowResults()
        {
            if (paused) Resume();
            resultsShown = true;
            InputGate.Blocked = true;
            ThirdPersonCamera.LockCursor(false);
            var players = S != null ? S.Players.OrderByDescending(p => p.bounty).ToList() : new System.Collections.Generic.List<NetPlayer>();
            float h = 470 + players.Count * 56;
            resultsPanel = UIKit.Rect(canvas.transform, "Results", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(900, h));
            UIKit.Image(resultsPanel, UIKit.Sprite("panel"), null, true).raycastTarget = true;
            UIKit.Label(resultsPanel, game.Won ? "VICTORY" : "EXPEDITION LOST", 0, 24, 900, 70, 64, game.Won ? UIKit.Gold : UIKit.Danger, TextAnchor.MiddleCenter);
            UIKit.Label(resultsPanel, game.OverReason, 40, 100, 820, 40, 24, UIKit.Pale, TextAnchor.MiddleCenter);
            int mins = (int)(game.Elapsed / 60f), secs = (int)(game.Elapsed % 60f);
            UIKit.Label(resultsPanel, $"Time  {mins}:{secs:00}      Monsters hunted  {game.TeamKills}      Bounty  {game.TeamBounty:0} / {game.Goal}", 40, 146, 820, 36, 24, UIKit.Muted, TextAnchor.MiddleCenter);

            float y = 206;
            UIKit.Label(resultsPanel, "DIVER", 70, y, 300, 36, 22, UIKit.Muted);
            UIKit.Label(resultsPanel, "HUNTED", 430, y, 120, 36, 22, UIKit.Muted, TextAnchor.MiddleCenter);
            UIKit.Label(resultsPanel, "BOUNTY", 560, y, 120, 36, 22, UIKit.Muted, TextAnchor.MiddleCenter);
            UIKit.Label(resultsPanel, "DEATHS", 690, y, 120, 36, 22, UIKit.Muted, TextAnchor.MiddleCenter);
            y += 42;
            bool first = true;
            foreach (var p in players)
            {
                var row = UIKit.TopLeft(resultsPanel, "Row", 50, y, 800, 50);
                UIKit.Image(row, UIKit.Sprite("field"), null, true);
                UIKit.Image(UIKit.TopLeft(row, "Colour", 10, 9, 32, 32), null, DiverAppearance.Palettes[Mathf.Clamp(p.variant, 0, 5)].suit);
                string medal = first && p.bounty > 0 ? "  <color=#F7BB2A>TOP HUNTER</color>" : "";
                UIKit.Label(row, p.name + (S != null && p.id == S.LocalId ? " (you)" : "") + medal, 56, 0, 330, 50, 24, UIKit.Pale);
                UIKit.Label(row, p.kills.ToString(), 380, 0, 120, 50, 26, UIKit.Pale, TextAnchor.MiddleCenter);
                UIKit.Label(row, p.bounty.ToString("0"), 510, 0, 120, 50, 26, UIKit.Gold, TextAnchor.MiddleCenter);
                UIKit.Label(row, p.deaths.ToString(), 640, 0, 120, 50, 26, UIKit.Pale, TextAnchor.MiddleCenter);
                y += 56;
                first = false;
            }
            bool host = S == null || S.IsServer;
            if (host) UIKit.Button(resultsPanel, "PLAY AGAIN", 50, h - 40 - 66, 330, 66, () => game.PlayAgain(), true, 30, "play");
            else UIKit.Label(resultsPanel, "Waiting for the host to start again...", 50, h - 40 - 66, 420, 66, 22, UIKit.Muted);
            UIKit.Button(resultsPanel, "MAIN MENU", 900 - 50 - 300, h - 40 - 66, 300, 66, () => { if (S != null) S.Leave(); }, false, 28, "back");
        }

        // ================================================================== HUD (contract, feed, scoreboard)
        void OnGUI()
        {
            if (!game) return;
            if (!white) { white = new Texture2D(1, 1); white.SetPixel(0, 0, Color.white); white.Apply(); }
            if (small == null)
            {
                small = new GUIStyle(GUI.skin.label) { fontSize = 15, fontStyle = FontStyle.Bold, richText = true };
                right = new GUIStyle(small) { alignment = TextAnchor.MiddleRight };
                bold = new GUIStyle(small) { fontSize = 18, alignment = TextAnchor.MiddleCenter };
                big = new GUIStyle(small) { fontSize = 22, alignment = TextAnchor.MiddleLeft };
            }

            DiveHud.Contract(game.TeamBounty, game.Goal);
            float fy = DiveHud.FeedY;
            if (Screen.width >= 660 && Time.timeSinceLevelLoad < 7f)
            {
                small.normal.textColor = new Color(.8f,.94f,1,Mathf.Clamp01(7-Time.timeSinceLevelLoad));
                GUI.Label(new Rect(20,62,180,24), "H   Controls", small);
            }
            foreach (var line in game.Feed)
            {
                float age = Time.unscaledTime - line.time;
                float a = Mathf.Clamp01(9f - age);
                float feedWidth = Mathf.Min(Screen.width-20, 386);
                var r = new Rect(Screen.width-feedWidth-10, fy, feedWidth, 24);
                right.fontSize = Screen.width < 660 ? 11 : 14;
                GUI.color = new Color(0, 0, 0, 0.45f * a); GUI.DrawTexture(r, white);
                GUI.color = Color.white;
                var c = line.colour; c.a = a;
                right.normal.textColor = c;
                GUI.Label(new Rect(r.x, r.y, r.width - 8, r.height), line.text, right);
                fy += 27;
            }

            // scoreboard (hold Tab)
            var kb = Keyboard.current;
            if (kb != null && kb.tabKey.isPressed && !resultsShown && S != null) Scoreboard();
        }

        void Scoreboard()
        {
            var players = S.Players.OrderByDescending(p => p.bounty).ToList();
            float w = 620, h = 90 + players.Count * 38, x = (Screen.width - w) / 2f, y = Screen.height * 0.22f;
            GUI.color = new Color(0.02f, 0.06f, 0.08f, 0.85f); GUI.DrawTexture(new Rect(x, y, w, h), white);
            GUI.color = UIKit.Gold; GUI.DrawTexture(new Rect(x, y, w, 3), white);
            GUI.color = Color.white;
            big.normal.textColor = UIKit.Gold;
            GUI.Label(new Rect(x + 20, y + 8, w, 34), "SCOREBOARD", big);
            small.normal.textColor = UIKit.Muted;
            GUI.Label(new Rect(x + 20, y + 46, 200, 24), "DIVER", small);
            GUI.Label(new Rect(x + 300, y + 46, 90, 24), "HUNTED", small);
            GUI.Label(new Rect(x + 400, y + 46, 90, 24), "BOUNTY", small);
            GUI.Label(new Rect(x + 510, y + 46, 90, 24), "DEATHS", small);
            float ry = y + 76;
            foreach (var p in players)
            {
                GUI.color = DiverAppearance.Palettes[Mathf.Clamp(p.variant, 0, 5)].suit;
                GUI.DrawTexture(new Rect(x + 20, ry + 6, 16, 16), white);
                GUI.color = Color.white;
                small.normal.textColor = p.id == S.LocalId ? Color.white : new Color(0.85f, 0.9f, 0.92f);
                GUI.Label(new Rect(x + 46, ry, 250, 28), p.name + (p.isHost ? "  <color=#F7BB2A>host</color>" : ""), small);
                GUI.Label(new Rect(x + 300, ry, 90, 28), p.kills.ToString(), small);
                GUI.Label(new Rect(x + 400, ry, 90, 28), p.bounty.ToString("0"), small);
                GUI.Label(new Rect(x + 510, ry, 90, 28), p.deaths.ToString(), small);
                ry += 38;
            }
        }
    }
}
