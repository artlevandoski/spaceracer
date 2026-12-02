using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Random = UnityEngine.Random;

namespace SpaceRacer
{
    /// <summary>
    /// The Space Racer game: title, race and run-complete screens on a 1920x1080 stage.
    /// A line-for-line port of the web build (space-racer 0.0.13); all coordinates are the
    /// original's pixels with y pointing down.
    /// </summary>
    public sealed class SpaceRacerGame
    {
        enum ScreenId { Title, Play, End }
        enum Phase { Waiting, Countdown, Go, Racing }

        sealed class Level
        {
            public string name;
            public int number;
            public Texture2D texture;
        }

        sealed class Racer
        {
            public RectTransform node;
            public RectTransform trail;
            public RectTransform fallback;
            public RawImage artwork;
            public bool active;
            public bool scored;
            public float x;
            public float y;
        }

        sealed class Scroller
        {
            public RectTransform node;
            public float baseY;
        }

        // ---- Layout and tuning constants (names from the original in comments) ----
        static readonly float[] kLanes = { 680f, 960f, 1240f };     // pm
        const float kShipSize = 210f;                                // Fs
        const float kHitHalfWidth = 145f;                            // gm
        const float kHitAbove = 100f;                                // Da
        const float kHitBelow = 65f;                                 // mm
        const float kSpawnSpacing = 350f;                            // Oa
        const float kSteerLeft = 574f;                               // xe
        const float kSteerRight = 1346f;                             // Ls
        const float kShipHalfWidth = 54f;                            // Mi
        const float kSteerTop = 780f;                                // Gs
        static readonly int[] kFallbackColors = { 16740476, 16758364, 13469439 }; // ym
        const float kCrashTime = 0.32f;                              // P
        const float kBackgroundFade = 1.5f;                          // bt
        const int kPointsPerScenery = 25;

        static float Speed(int score) => 250f + 550f * Mathf.Log(1f + (score / 10) * 0.22f); // Or

        // ---- Text styles ----
        static readonly TextStyle sTitle = new TextStyle(112, "#f5f8ff");
        static readonly TextStyle sHeading = new TextStyle(54, "#fff1c7", "#631477", 5);
        static readonly TextStyle sBig = new TextStyle(112, "#ffbf34", "#631477", 7);
        static readonly TextStyle sBody = new TextStyle(30, "#b4c9de");
        static readonly TextStyle sSmall = new TextStyle(22, "#8ca8bd");
        static readonly TextStyle sPill = new TextStyle(36, "#071a2c");
        static readonly TextStyle sInstructions = new TextStyle(31, "#fff1c7", "#53216c", 4, 42);
        static readonly TextStyle sStartPrompt = new TextStyle(35, "#fff1c7", "#53216c", 4, 46);
        static readonly TextStyle sButton = new TextStyle(38, "#fff4cb", "#631477", 5);
        static readonly TextStyle sLabel = new TextStyle(22, "#fff1c7", "#53216c", 3);
        static readonly TextStyle sLap = new TextStyle(42, "#ffbf34", "#631477", 5);
        static readonly TextStyle sScore = new TextStyle(58, "#ffbf34", "#631477", 5);

        // ---- Dependencies ----
        readonly Func<bool> m_OnDevice;
        readonly Action<bool> m_SetMenuScreen;   // e: true outside the race
        readonly Action<bool> m_SetMusic;        // i: race music on/off
        readonly Action<bool> m_SetMusicPaused;  // r: race paused overlay showing

        // ---- State ----
        ScreenId m_Screen = ScreenId.Title;
        int m_Score;
        float m_SpawnTimer;
        int m_LastLane = -1;
        int m_Scenery;
        int m_Lap = 1;
        readonly int[] m_LaneIdle = new int[3];
        readonly int m_StartRegion;

        Vector2? m_Ship;
        bool m_ShipFresh;
        bool m_OffTrack;
        Phase m_Phase = Phase.Waiting;
        float m_CountdownTime;
        int m_CountdownShown;
        float m_GoTimer;

        readonly PlayerProfiles m_Profiles;
        bool m_ProfileListOpen;
        float m_PollTimer;
        int m_ProfileVersionSeen = -1;

        float m_Crash;
        float m_Scroll;
        int m_ShipArtIndex;
        float m_TrailTime;

        // Background crossfade
        RawImage m_BgCurrent, m_BgNext;
        float m_FadeTime;
        bool m_Fading;

        readonly List<Level> m_Levels;
        readonly List<Texture2D> m_ShipArt = new List<Texture2D>();

        // ---- Audio ----
        readonly AudioSource m_PassSource;
        readonly AudioSource m_BeepSource;
        readonly AudioClip m_BeepShort, m_BeepLong;

        // ---- Scene graph ----
        readonly RectTransform m_World;          // C (shaken on crash)
        readonly RectTransform m_OpeningBg;      // F
        readonly RectTransform m_RaceScreen;     // Tt
        readonly List<Scroller> m_LaneMarkers = new List<Scroller>();
        readonly List<Scroller> m_EdgeLights = new List<Scroller>();
        readonly List<Racer> m_Racers = new List<Racer>();
        readonly RectTransform m_StartingZone;   // ni
        readonly RectTransform m_StartPrompt;    // fs
        readonly RectTransform m_Countdown;      // Ae
        readonly TextMeshProUGUI m_CountdownText;
        readonly RectTransform m_PlayerTrail;    // gs
        readonly RectTransform m_PlayerShip;     // Zi
        readonly TextMeshProUGUI m_ScoreText;    // ys
        readonly TextMeshProUGUI m_LevelText;    // xs
        readonly TextMeshProUGUI m_LapText;      // ye
        readonly RectTransform m_PausePanel;     // We
        readonly TextMeshProUGUI m_PiecePrompt;  // Hn
        readonly TextMeshProUGUI m_SteerPrompt;  // Vn
        readonly RectTransform m_TitleScreen;    // Gt
        readonly RectTransform m_ProfileButton;  // Ht
        readonly TextMeshProUGUI m_ProfileInitial; // oi
        readonly TextMeshProUGUI m_ProfileName;  // tr
        readonly RectTransform m_ProfileList;    // Vt
        readonly RectTransform m_EndScreen;      // oe
        readonly TextMeshProUGUI m_EndScore;     // ai

        public SpaceRacerGame(RectTransform stage, GameObject audioHost, Func<bool> onDevice,
            Action<bool> setMenuScreen, Action<bool> setMusic, Action<bool> setMusicPaused, int startRegion = 1)
        {
            m_OnDevice = onDevice;
            m_SetMenuScreen = setMenuScreen;
            m_SetMusic = setMusic;
            m_SetMusicPaused = setMusicPaused;
            m_Profiles = new PlayerProfiles(onDevice);

            m_Levels = LoadLevels();
            m_StartRegion = Mathf.Clamp(startRegion - 1, 0, Mathf.Max(0, m_Levels.Count - 1));

            m_PassSource = audioHost.AddComponent<AudioSource>();
            m_PassSource.playOnAwake = false;
            m_PassSource.clip = Resources.Load<AudioClip>("SpaceRacer/Audio/ship pass");
            m_PassSource.volume = 0.12f;
            m_BeepSource = audioHost.AddComponent<AudioSource>();
            m_BeepSource.playOnAwake = false;
            m_BeepShort = Beep.Create(620f, 0.16f);
            m_BeepLong = Beep.Create(880f, 0.55f);

            var uiTex = new Func<string, Texture2D>(n => Resources.Load<Texture2D>("SpaceRacer/UI/" + n));

            // ===== World (backdrop + race), shaken on crash =====
            m_World = Ui.Node("world", stage);
            var backdrop = Ui.Node("backdrop", m_World);
            Ui.Shape("backdropFill", backdrop).Rect(0, 0, 1920, 1080).Fill(596785);

            m_OpeningBg = Ui.Node("openingBackground", backdrop);
            m_BgCurrent = Ui.Image("bgA", m_OpeningBg, null, 0, 0, 0, 0);
            m_BgNext = Ui.Image("bgB", m_OpeningBg, null, 0, 0, 0, 0);
            m_BgCurrent.gameObject.SetActive(false);
            m_BgNext.gameObject.SetActive(false);
            m_Scenery = 0;
            LoadBackground(false);

            var highway = Ui.Node("highway", backdrop);
            var glowNode = Ui.Node("trackEdgeGlow", highway);
            var glow = Ui.Shape("glow", glowNode);
            for (int a = 0; a < 24; a++)
            {
                float e = a * 4f, y = 1f - a / 24f;
                foreach (float d in new[] { 486f - e - 4f, 1434f + e })
                {
                    glow.Rect(d, 0, 4, 1080).Fill(67344, 0.12f * y);
                    glow.Rect(d, 0, 4, 1080).Fill(4118254, 0.105f * y * y);
                }
            }

            var trackFallback = Ui.Shape("trackFallback", highway);
            trackFallback.Rect(486, 0, 948, 1080).Fill(133913, 0.42f)
                .Rect(510, 0, 900, 1080).Fill(465453, 0.92f);
            foreach (float a in new[] { 540f, 820f, 1100f })
                trackFallback.Rect(a, 0, 270, 1080).Fill(1589594, 0.14f);
            foreach (float a in new[] { 510f, 1400f })
            {
                trackFallback.Rect(a - 13, 0, 30, 1080).Fill(3325406, 0.06f)
                    .Rect(a - 5, 0, 14, 1080).Fill(4905970, 0.16f)
                    .Rect(a, 0, 4, 1080).Fill(10614271, 0.8f);
            }
            foreach (float a in new[] { 820f, 1100f })
                trackFallback.Rect(a - 1, 0, 2, 1080).Fill(7066591, 0.14f);

            var trackArt = Ui.Node("trackArtwork", highway, 486, 0);
            var trackTex = uiTex("Orbital-Raceway-Track");
            if (trackTex != null)
            {
                Ui.Image("track", trackArt, trackTex, 0, 0, 948, 1080);
                trackFallback.gameObject.SetActive(false);
            }

            var laneMarkers = Ui.Node("laneMarkers", highway);
            foreach (float a in new[] { 820f, 1100f })
                for (float e = -160; e < 1200; e += 160)
                {
                    var m = Ui.Shape("marker", laneMarkers, a, e);
                    m.RoundRect(-5, -24, 10, 48, 4).Fill(6282733, 0.13f)
                        .RoundRect(-2, -20, 4, 40, 2).Fill(12843775, 0.52f);
                    m_LaneMarkers.Add(new Scroller { node = m.rectTransform, baseY = e });
                }

            var edgeLights = Ui.Node("edgeLights", highway);
            foreach (float a in new[] { 528f, 1392f })
                for (float e = -160; e < 1200; e += 160)
                {
                    var m = Ui.Shape("light", edgeLights, a, e);
                    m.RoundRect(-4, -12, 8, 24, 3).Fill(9106431, 0.55f);
                    m_EdgeLights.Add(new Scroller { node = m.rectTransform, baseY = e });
                }

            // ===== Race screen =====
            m_RaceScreen = Ui.Node("raceScreen", m_World);
            var traffic = Ui.Node("traffic", m_RaceScreen);
            foreach (var n in new[] { "Orange-Fork", "Pink-Dart", "Purple-Manta", "Yellow-Pod" })
            {
                var t = Resources.Load<Texture2D>("SpaceRacer/Ships/" + n);
                if (t != null) m_ShipArt.Add(t);
            }
            for (int i = 0; i < 12; i++)
            {
                var node = Ui.Node("racer", traffic);
                var trail = BuildTrail(node, 65);
                var fallback = BuildShip(node, kFallbackColors[i % 3]);
                fallback.localScale = Vector3.one * (kShipSize / 120f);
                var art = Ui.CenteredImage("artwork", node, null);
                art.gameObject.SetActive(false);
                node.gameObject.SetActive(false);
                m_Racers.Add(new Racer { node = node, trail = trail, fallback = fallback, artwork = art });
            }

            Ui.Shape("steeringArea", m_RaceScreen)
                .Rect(kSteerLeft, kSteerTop, kSteerRight - kSteerLeft, 1080 - kSteerTop).Fill(5563903, 0.09f)
                .Rect(kSteerLeft, kSteerTop, kSteerRight - kSteerLeft, 3).Fill(5563903, 0.35f);

            m_StartingZone = Ui.Node("startingZone", m_RaceScreen);
            var zoneArt = Ui.Node("startingZoneArtwork", m_StartingZone, kSteerLeft, 750);
            var zoneTex = uiTex("starting zone");
            if (zoneTex != null) Ui.Image("zone", zoneArt, zoneTex, 0, 0, kSteerRight - kSteerLeft, 330);

            m_StartPrompt = Ui.Node("startPromptGroup", m_RaceScreen);
            Ui.Text("startPrompt", m_StartPrompt, "Place Your Ship in the Starting Area\nto Start Your Race!",
                sStartPrompt, 960, 500, true);

            m_Countdown = Ui.Node("countdown", m_RaceScreen);
            Ui.Shape("countdownPanel", m_Countdown)
                .RoundRect(835, 420, 250, 160, 25).Fill(464162, 0.94f).Stroke(5622236, 3);
            m_CountdownText = Ui.Text("countdownText", m_Countdown, "3", sBig, 960, 500, true);

            m_PlayerTrail = BuildTrail(m_RaceScreen, 48);
            m_PlayerShip = BuildShip(m_RaceScreen, 7399408);

            var scorePanel = Ui.Node("scorePanel", m_RaceScreen, 32, 48);
            var scoreTex = uiTex("Space-Racer-Scoreboard");
            var scoreArt = Ui.Node("scoreBoardArtwork", scorePanel);
            if (scoreTex != null) Ui.Image("board", scoreArt, scoreTex, 0, 0, 405, 223);
            Ui.Text("scoreLabel", scorePanel, "SHIPS PASSED", sLabel, 202.5f, 44, true);
            m_ScoreText = Ui.Text("score", scorePanel, "0", sScore, 202.5f, 105, true);
            m_LevelText = Ui.Text("level", scorePanel, m_Levels.Count > 0 ? m_Levels[0].name : "SPACE",
                sLabel, 202.5f, 183, true);

            var lapPanel = Ui.Node("lapPanel", m_RaceScreen, 1450, 48);
            var lapFallback = Ui.Shape("lapFallback", lapPanel)
                .RoundRect(0, 0, 220, 121, 22).Fill(464162, 0.94f).Stroke(5622236, 3);
            var lapArt = Ui.Node("lapArtwork", lapPanel);
            if (scoreTex != null)
            {
                Ui.Image("board", lapArt, scoreTex, 0, 0, 220, 121);
                Ui.Shape("inset", lapArt).RoundRect(10, 13, 200, 95, 14).Fill(1120034);
                lapFallback.gameObject.SetActive(false);
            }
            Ui.Text("lapLabel", lapPanel, "LAP", sLabel, 110, 24, true);
            m_LapText = Ui.Text("lap", lapPanel, "1", sLap, 110, 72, true);

            m_PausePanel = Ui.Node("piecePause", m_RaceScreen);
            Ui.Shape("piecePausePanel", m_PausePanel)
                .RoundRect(610, 420, 700, 210, 28).Fill(464162, 0.94f).Stroke(5622236, 3);
            Ui.Text("piecePauseTitle", m_PausePanel, "PAUSED", sHeading, 960, 480, true);
            m_PiecePrompt = Ui.Text("piecePrompt", m_PausePanel, "PLACE A WEDGE TO RACE", sBody, 960, 555, true);
            m_SteerPrompt = Ui.Text("steeringPrompt", m_PausePanel, "MOVE SHIP BACK TO THE GLOWING AREA",
                sBody, 960, 555, true);

            // ===== Title screen =====
            m_TitleScreen = Ui.Node("titleScreen", stage);
            Ui.Shape("titlePanel", m_TitleScreen)
                .RoundRect(450, 175, 1020, 720, 42).Fill(464162, 0.94f)
                .RoundRect(450, 175, 1020, 720, 42).Stroke(3562354, 3);
            var borderTex = uiTex("Space-Racer-Title-Border");
            var border = Ui.Node("titleBorder", m_TitleScreen, 450, 175);
            if (borderTex != null) Ui.Image("border", border, borderTex, 0, 0, 1020, 720);

            var titleText = Ui.Text("titleText", m_TitleScreen, "SPACE RACER", sTitle, 960, 355, true);
            var logoTex = uiTex("Chunky Space Racer Toy Logo");
            var logoNode = Ui.Node("titleLogo", m_TitleScreen, 960, 355);
            if (logoTex != null)
            {
                var logo = Ui.CenteredImage("logo", logoNode, logoTex);
                float s = Mathf.Min(820f / logoTex.width, 290f / logoTex.height);
                logo.rectTransform.sizeDelta = new Vector2(logoTex.width * s, logoTex.height * s);
                titleText.gameObject.SetActive(false);
            }

            Ui.Text("instructions", m_TitleScreen, "Slide within the glowing area.\nDodge ships to score points.",
                sInstructions, 960, 565, true);

            BuildButton(m_TitleScreen, "startButton", 760, 675, 400, 96, 30, 13968287, 16758043, 5,
                "START RUN", sButton);

            Ui.Text("version", m_TitleScreen, VersionLabel(), sSmall, 48, 1020);

            m_ProfileButton = Ui.Node("profileButton", m_TitleScreen, 24, 24);
            var profileBg = Ui.Shape("profileBg", m_ProfileButton)
                .RoundRect(0, 0, 350, 112, 24).Fill(1059648).Stroke(5622236, 3);
            var frameTex = uiTex("playing as frame");
            var frame = Ui.Node("profileFrame", m_ProfileButton);
            if (frameTex != null)
            {
                Ui.Image("frame", frame, frameTex, -26, -43, 402, 202);
                profileBg.Clear().RoundRect(0, 0, 350, 112, 24).Fill(1059648);
            }
            Ui.Shape("avatar", m_ProfileButton).Circle(53, 56, 34).Fill(6966684);
            m_ProfileInitial = Ui.Text("initial", m_ProfileButton, "?", sHeading, 53, 56, true);
            Ui.Text("profileLabel", m_ProfileButton, "PLAYING AS", sSmall, 100, 16);
            m_ProfileName = Ui.Text("profileName", m_ProfileButton, "Nobody", sBody, 100, 46);
            var arrow = Ui.Text("profileArrow", m_ProfileButton, "▾", sBody, 310, 42);
            if (arrow.font != null && !arrow.font.HasCharacter('▾', true, true))
            {
                arrow.gameObject.SetActive(false);
                Ui.Shape("profileArrowShape", m_ProfileButton).Poly(311, 55, 327, 55, 319, 66).Fill(0xB4C9DE);
            }

            m_ProfileList = Ui.Node("profileList", m_TitleScreen, 24, 145);
            Ui.Shape("profileListBg", m_ProfileList)
                .RoundRect(0, 0, 350, 220, 20).Fill(1059648).Stroke(5622236, 3);
            Ui.Text("previewProfilesLabel", m_ProfileList, "PREVIEW PROFILES", sSmall, 20, 12);
            Ui.Text("previewProfileAda", m_ProfileList, "Ada", sBody, 24, 45);
            Ui.Text("previewProfileBen", m_ProfileList, "Ben", sBody, 24, 100);
            Ui.Text("previewProfileCleo", m_ProfileList, "Cleo", sBody, 24, 155);
            m_ProfileList.gameObject.SetActive(false);

            // ===== End screen =====
            m_EndScreen = Ui.Node("endScreen", stage);
            Ui.Shape("endBackdropDim", m_EndScreen).Rect(0, 0, 1920, 1080).Fill(0, 0.35f);
            Ui.Shape("endPanel", m_EndScreen)
                .RoundRect(550, 230, 820, 620, 38).Fill(464162, 0.96f)
                .RoundRect(550, 230, 820, 620, 38).Stroke(3562354, 3);
            var endTex = uiTex("Game Over Scoreboard");
            var endArt = Ui.Node("endScoreboardArtwork", m_EndScreen, 550, 230);
            if (endTex != null) Ui.Image("board", endArt, endTex, 0, 0, 820, 620);
            Ui.Text("endTitle", m_EndScreen, "RUN COMPLETE", sHeading, 960, 330, true);
            Ui.Text("endLabel", m_EndScreen, "SHIPS PASSED", sInstructions, 960, 430, true);
            m_EndScore = Ui.Text("endScore", m_EndScreen, "0", sBig, 960, 520, true);
            BuildButton(m_EndScreen, "retryButton", 760, 650, 400, 96, 30, 13968287, 16758043, 5,
                "PLAY AGAIN", sButton);
            BuildButton(m_EndScreen, "titleReturnButton", 760, 765, 400, 65, 22, 2181213, 5622236, 3,
                "CHANGE PLAYER", sLabel);

            SetScreen(ScreenId.Title);
        }

        // ================= Public API (mirrors the original's returned object) =================

        public void Restart() => StartRun();

        public void ReturnToTitle()
        {
            m_Crash = 0f;
            m_World.anchoredPosition = Vector2.zero;
            SetScreen(ScreenId.Title);
        }

        public void Step(float dt)
        {
            if (m_Screen == ScreenId.Title)
            {
                m_PollTimer += dt;
                if (m_PollTimer >= 1f)
                {
                    m_PollTimer = 0f;
                    PollProfiles();
                }
                RefreshProfileButton();
                return;
            }
            if (m_Screen != ScreenId.Play) return;

            if (m_Phase == Phase.Waiting || m_Phase == Phase.Countdown)
            {
                bool inZone = m_Ship.HasValue && m_ShipFresh
                              && m_Ship.Value.x >= kSteerLeft + kShipHalfWidth
                              && m_Ship.Value.x <= kSteerRight - kShipHalfWidth
                              && m_Ship.Value.y >= kSteerTop && m_Ship.Value.y <= 1080f;
                if (!inZone)
                {
                    if (m_Phase == Phase.Countdown)
                    {
                        m_Phase = Phase.Waiting;
                        m_StartPrompt.gameObject.SetActive(true);
                        m_Countdown.gameObject.SetActive(false);
                    }
                    return;
                }
                if (m_Phase == Phase.Waiting)
                {
                    m_Phase = Phase.Countdown;
                    m_CountdownTime = 0f;
                    m_CountdownShown = 0;
                    m_StartPrompt.gameObject.SetActive(false);
                    m_Countdown.gameObject.SetActive(true);
                    m_CountdownText.text = "3";
                    PlayBeep(false);
                    return;
                }
                m_CountdownTime += dt;
                int z = Mathf.Min(3, Mathf.FloorToInt(m_CountdownTime));
                if (z > m_CountdownShown)
                {
                    m_CountdownShown = z;
                    m_CountdownText.text = z == 3 ? "GO!" : (3 - z).ToString();
                    PlayBeep(z == 3);
                    if (z == 3)
                    {
                        m_Phase = Phase.Go;
                        m_GoTimer = 0.7f;
                        m_StartingZone.gameObject.SetActive(false);
                        m_SetMusic(true);
                    }
                }
                if (m_Phase == Phase.Countdown) return;
            }

            if (m_Phase == Phase.Go)
            {
                m_GoTimer -= dt;
                if (m_GoTimer <= 0f)
                {
                    m_Phase = Phase.Racing;
                    m_Countdown.gameObject.SetActive(false);
                }
            }

            if (m_OffTrack) return;

            if (m_Crash > 0f)
            {
                m_Crash = Mathf.Max(0f, m_Crash - dt);
                float d = kCrashTime - m_Crash, k = m_Crash / kCrashTime;
                m_World.anchoredPosition = new Vector2(Mathf.Sin(d * 75f) * 14f * k, -Mathf.Sin(d * 93f) * 9f * k);
                if (m_Crash == 0f)
                {
                    m_World.anchoredPosition = Vector2.zero;
                    EndRun();
                }
                return;
            }

            if (!m_Ship.HasValue) return;
            var ship = m_Ship.Value;

            m_TrailTime += dt;
            int frame = Mathf.FloorToInt(m_TrailTime * 8f) % 2;
            SetTrailFrame(m_PlayerTrail, frame);
            foreach (var r in m_Racers) SetTrailFrame(r.trail, frame);

            if (m_Fading)
            {
                m_FadeTime = Mathf.Min(kBackgroundFade, m_FadeTime + dt);
                SetAlpha(m_BgNext, m_FadeTime / kBackgroundFade);
                if (m_FadeTime >= kBackgroundFade)
                {
                    m_BgCurrent.gameObject.SetActive(false);
                    (m_BgCurrent, m_BgNext) = (m_BgNext, m_BgCurrent);
                    m_Fading = false;
                }
            }

            if (ship.x - kShipHalfWidth <= kSteerLeft || ship.x + kShipHalfWidth >= kSteerRight)
            {
                Crash();
                return;
            }

            m_Scroll = (m_Scroll + Speed(m_Score) * dt * 0.55f) % 160f;
            foreach (var s in m_LaneMarkers) SetY(s.node, s.baseY + m_Scroll);
            foreach (var s in m_EdgeLights) SetY(s.node, s.baseY + m_Scroll);

            m_SpawnTimer -= dt;
            if (m_SpawnTimer <= 0f)
            {
                var free = m_Racers.FirstOrDefault(r => !r.active);
                bool spaced = m_Racers.All(r => !r.active || r.y >= -kShipSize / 2f + kSpawnSpacing);
                if (free != null && spaced)
                {
                    int lane = Array.FindIndex(m_LaneIdle, v => v >= 3);
                    if (lane < 0)
                    {
                        lane = Random.Range(0, 3);
                        if (lane == m_LastLane) lane = (lane + 1 + Random.Range(0, 2)) % 3;
                    }
                    for (int i = 0; i < m_LaneIdle.Length; i++)
                        m_LaneIdle[i] = i == lane ? 0 : m_LaneIdle[i] + 1;
                    m_LastLane = lane;

                    if (m_ShipArt.Count > 0)
                    {
                        var tex = m_ShipArt[m_ShipArtIndex++ % m_ShipArt.Count];
                        free.artwork.texture = tex;
                        float sc = kShipSize / Mathf.Max(tex.width, tex.height);
                        free.artwork.rectTransform.sizeDelta = new Vector2(tex.width * sc, tex.height * sc);
                        free.artwork.gameObject.SetActive(true);
                        free.fallback.gameObject.SetActive(false);
                        var place = kTrailPlacement.TryGetValue(tex.name, out var p) ? p : kDefaultTrail;
                        DrawTrail(free.trail, place.x, place.y);
                    }

                    free.x = kLanes[lane];
                    free.y = -kShipSize / 2f;
                    free.scored = false;
                    free.active = true;
                    free.node.gameObject.SetActive(true);
                }
                m_SpawnTimer = free != null && spaced
                    ? Mathf.Max(0.45f, kSpawnSpacing / Speed(m_Score))
                    : 0.05f;
            }

            foreach (var r in m_Racers)
            {
                if (!r.active) continue;
                r.y += Speed(m_Score) * dt;
                Ui.SetPos(r.node, r.x, r.y);

                if (Mathf.Abs(r.x - ship.x) <= kHitHalfWidth && ship.y > r.y - kHitAbove && ship.y < r.y + kHitBelow)
                {
                    Crash();
                    return;
                }

                if (!r.scored && r.y > ship.y + kHitAbove)
                {
                    r.scored = true;
                    m_Score++;
                    PlayPass();
                    m_ScoreText.text = m_Score.ToString();
                    if (m_Score % kPointsPerScenery == 0)
                    {
                        m_Scenery = (m_Scenery + 1) % Mathf.Max(1, m_Levels.Count);
                        if (m_Scenery == 0 && m_Levels.Count > 0)
                        {
                            m_Lap++;
                            UpdateLap();
                        }
                        LoadBackground(true);
                        m_LevelText.text = m_Scenery < m_Levels.Count ? m_Levels[m_Scenery].name : "SPACE";
                    }
                }

                if (r.y > 1080f + kShipSize / 2f)
                {
                    r.active = false;
                    r.node.gameObject.SetActive(false);
                }
            }
        }

        /// <param name="ship">Ship position in stage pixels, or null when no ship is on the Board.</param>
        /// <param name="fresh">True when the position was reported recently (piece is down).</param>
        /// <param name="trailOffset">Where the engine trail sits relative to the ship position. Defaults to the
        /// original's (+24, 0) on device and (0, 0) for the drawn desktop ship.</param>
        public void Render(Vector2? ship, bool fresh = true, Vector2? trailOffset = null)
        {
            m_Ship = ship;
            m_ShipFresh = fresh;
            bool racing = m_Screen == ScreenId.Play && (m_Phase == Phase.Go || m_Phase == Phase.Racing);
            m_OffTrack = ship.HasValue && racing && (ship.Value.y < kSteerTop || ship.Value.y > 1080f);

            m_PlayerShip.gameObject.SetActive(ship.HasValue && !m_OnDevice());
            m_PlayerTrail.gameObject.SetActive(ship.HasValue);

            bool paused = racing && (!ship.HasValue || m_OffTrack) && m_Crash == 0f;
            m_PausePanel.gameObject.SetActive(paused);
            m_PiecePrompt.gameObject.SetActive(!ship.HasValue);
            m_SteerPrompt.gameObject.SetActive(ship.HasValue && m_OffTrack);
            m_SetMusicPaused(paused);

            if (ship.HasValue)
            {
                Ui.SetPos(m_PlayerShip, ship.Value.x, ship.Value.y);
                var off = trailOffset ?? (m_OnDevice() ? new Vector2(24f, 0f) : Vector2.zero);
                Ui.SetPos(m_PlayerTrail, ship.Value.x + off.x, ship.Value.y + off.y);
            }
        }

        /// <summary>A tap or click at stage coordinates.</summary>
        public void Press(float x, float y)
        {
            if (m_Screen == ScreenId.Title)
            {
                var bp = m_ProfileButton.anchoredPosition;
                float px = x - bp.x, py = y + bp.y;
                if (px >= 0 && px <= 350 && py >= 0 && py <= 112 && m_Profiles.known && !m_Profiles.picking)
                {
                    if (m_OnDevice())
                    {
                        PickProfile();
                    }
                    else
                    {
                        m_ProfileListOpen = !m_ProfileListOpen;
                        m_ProfileList.gameObject.SetActive(m_ProfileListOpen);
                    }
                    return;
                }

                var lp = m_ProfileList.anchoredPosition;
                float lx = x - lp.x, ly = y + lp.y;
                if (m_ProfileListOpen)
                {
                    if (lx >= 0 && lx <= 350 && ly >= 40 && ly < 205)
                    {
                        int idx = Mathf.FloorToInt((ly - 40) / 55f);
                        if (idx >= 0 && idx < PlayerProfiles.Preview.Length)
                        {
                            m_Profiles.Choose(PlayerProfiles.Preview[idx].id);
                            m_ProfileListOpen = false;
                            m_ProfileList.gameObject.SetActive(false);
                            PollProfiles();
                        }
                    }
                    else
                    {
                        m_ProfileListOpen = false;
                        m_ProfileList.gameObject.SetActive(false);
                    }
                    return;
                }

                if (x >= 760 && x <= 1160 && y >= 675 && y <= 771) StartRun();
            }
            else if (m_Screen == ScreenId.End)
            {
                if (x >= 760 && x <= 1160 && y >= 650 && y <= 746) StartRun();
                else if (x >= 760 && x <= 1160 && y >= 765 && y <= 830) SetScreen(ScreenId.Title);
            }
        }

        public void OnFocusRegained()
        {
            if (m_Screen == ScreenId.Title) PollProfiles();
        }

        // ================= Internals =================

        void SetScreen(ScreenId screen)
        {
            m_Screen = screen;
            m_TitleScreen.gameObject.SetActive(screen == ScreenId.Title);
            m_RaceScreen.gameObject.SetActive(screen == ScreenId.Play);
            m_EndScreen.gameObject.SetActive(screen == ScreenId.End);
            m_SetMenuScreen(screen != ScreenId.Play);
            m_SetMusic(screen == ScreenId.Play && (m_Phase == Phase.Go || m_Phase == Phase.Racing));
            if (screen == ScreenId.Title)
            {
                m_ProfileListOpen = false;
                m_ProfileList.gameObject.SetActive(false);
                PollProfiles();
            }
        }

        void StartRun()
        {
            if (m_Profiles.current == null) return;
            m_Phase = Phase.Waiting;
            m_CountdownTime = 0f;
            m_CountdownShown = 0;
            m_GoTimer = 0f;
            m_StartingZone.gameObject.SetActive(true);
            m_StartPrompt.gameObject.SetActive(true);
            m_Countdown.gameObject.SetActive(false);
            m_Crash = 0f;
            m_World.anchoredPosition = Vector2.zero;
            m_Score = m_StartRegion * kPointsPerScenery;
            m_Lap = 1;
            UpdateLap();
            m_SpawnTimer = 1.2f;
            m_LastLane = -1;
            Array.Clear(m_LaneIdle, 0, m_LaneIdle.Length);
            m_Scenery = m_StartRegion;
            LoadBackground(false);
            m_ScoreText.text = m_Score.ToString();
            m_LevelText.text = m_Scenery < m_Levels.Count ? m_Levels[m_Scenery].name : "SPACE";
            foreach (var r in m_Racers)
            {
                r.active = false;
                r.node.gameObject.SetActive(false);
            }
            SetScreen(ScreenId.Play);
        }

        void EndRun()
        {
            m_EndScore.text = m_Score.ToString();
            SetScreen(ScreenId.End);
        }

        void Crash() => m_Crash = kCrashTime;

        void UpdateLap()
        {
            m_LapText.text = m_Lap.ToString();
            m_LapText.rectTransform.localScale = Vector3.one;
            float w = m_LapText.preferredWidth;
            if (w > 150f) m_LapText.rectTransform.localScale = Vector3.one * (150f / w);
        }

        void LoadBackground(bool crossfade)
        {
            if (m_Scenery < 0 || m_Scenery >= m_Levels.Count) return;
            var tex = m_Levels[m_Scenery].texture;
            m_Fading = false;
            m_BgNext.gameObject.SetActive(false);
            SetAlpha(m_BgCurrent, 1f);
            if (tex == null) return;

            var target = crossfade && m_BgCurrent.gameObject.activeSelf ? m_BgNext : m_BgCurrent;
            target.texture = tex;
            float s = Mathf.Max(1920f / tex.width, 1080f / tex.height);
            target.rectTransform.sizeDelta = new Vector2(tex.width * s, tex.height * s);
            Ui.SetPos(target, (1920f - tex.width * s) / 2f, (1080f - tex.height * s) / 2f);
            target.gameObject.SetActive(true);
            if (target == m_BgNext)
            {
                m_BgNext.transform.SetAsLastSibling();
                SetAlpha(m_BgNext, 0f);
                m_FadeTime = 0f;
                m_Fading = true;
            }
            else
            {
                SetAlpha(m_BgCurrent, 1f);
            }
        }

        void PollProfiles() => m_Profiles.Poll();

        async void PickProfile()
        {
            await m_Profiles.Pick();
            PollProfiles();
        }

        void RefreshProfileButton()
        {
            if (m_ProfileVersionSeen == m_Profiles.version) return;
            m_ProfileVersionSeen = m_Profiles.version;
            m_ProfileButton.gameObject.SetActive(m_Profiles.known);
            var name = m_Profiles.current?.name;
            m_ProfileName.text = name ?? "Nobody";
            m_ProfileInitial.text = (name ?? "?").Substring(0, 1).ToUpperInvariant();
        }

        void PlayPass()
        {
            if (m_PassSource.clip == null) return;
            m_PassSource.Stop();
            m_PassSource.time = 0f;
            m_PassSource.Play();
        }

        void PlayBeep(bool go) => m_BeepSource.PlayOneShot(go ? m_BeepLong : m_BeepShort);

        static string VersionLabel()
        {
            var v = Application.version?.Trim() ?? "";
            if (v.Length == 0) return "build";
            return char.IsDigit(v[0]) ? "v" + v : v;
        }

        static List<Level> LoadLevels()
        {
            var re = new Regex(@"^(.+) - Level (\d+)$", RegexOptions.IgnoreCase);
            return Resources.LoadAll<Texture2D>("SpaceRacer/Backgrounds")
                .Select(t => (t, m: re.Match(t.name)))
                .Where(p => p.m.Success)
                .Select(p => new Level
                {
                    name = p.m.Groups[1].Value.ToUpperInvariant(),
                    number = int.Parse(p.m.Groups[2].Value),
                    texture = p.t,
                })
                .OrderBy(l => l.number)
                .ThenBy(l => l.name, StringComparer.Ordinal)
                .ToList();
        }

        static void SetTrailFrame(RectTransform trail, int frame)
        {
            trail.GetChild(0).gameObject.SetActive(frame == 0);
            trail.GetChild(1).gameObject.SetActive(frame == 1);
        }

        static void SetY(RectTransform rt, float y)
        {
            var p = rt.anchoredPosition;
            rt.anchoredPosition = new Vector2(p.x, -y);
        }

        static void SetAlpha(Graphic g, float a)
        {
            var c = g.color;
            c.a = a;
            g.color = c;
        }

        /// <summary>The fallback vector ship (Wa in the original).</summary>
        static RectTransform BuildShip(Transform parent, int color)
        {
            var s = Ui.Shape("ship", parent);
            s.Poly(0, -56, 42, -10, 54, 38, 20, 27, 0, 43, -20, 27, -54, 38, -42, -10).Fill(color)
                .Poly(0, -34, 16, -3, 0, 10, -16, -3).Fill(14220031)
                .Poly(-25, 31, -13, 55, 0, 38, 13, 55, 25, 31).Fill(16765309);
            return s.rectTransform;
        }

        /// <summary>
        /// Where each enemy ship's two engine flames go: the y the flames start at (below the ship's centre)
        /// and their distance either side of centre, in stage pixels at the 210 px ship size.
        /// The original used one placement (65, ±19) for every ship, which only lines up with Pink-Dart.
        /// The others are measured from their artwork: flames start ~12 px above the body's bottom edge
        /// at the nozzle, matching how they tuck under Pink-Dart.
        /// </summary>
        static readonly Dictionary<string, Vector2> kTrailPlacement = new Dictionary<string, Vector2>
        {
            { "Pink-Dart", new Vector2(65f, 19f) },
            { "Orange-Fork", new Vector2(83f, 11f) },    // twin grooves on the tail
            { "Purple-Manta", new Vector2(58f, 54f) },   // vents on the wings
            { "Yellow-Pod", new Vector2(82f, 32.5f) },   // the two nozzles
        };

        static readonly Vector2 kDefaultTrail = new Vector2(65f, 19f);

        /// <summary>The two-frame engine flame (za in the original).</summary>
        static RectTransform BuildTrail(Transform parent, float s, float half = 19f)
        {
            var node = Ui.Node("trail", parent);
            for (int e = 0; e < 2; e++)
            {
                var g = Ui.Shape("frame" + e, node);
                g.gameObject.SetActive(e == 0);
            }
            DrawTrail(node, s, half);
            return node;
        }

        /// <summary>Draws both flame frames with flames centred at ±half, starting s below the ship centre.</summary>
        static void DrawTrail(RectTransform trail, float s, float half)
        {
            for (int e = 0; e < 2; e++)
            {
                var g = trail.GetChild(e).GetComponent<Shape>();
                g.Clear();
                foreach (float r in new[] { -half - 6f, half - 6f })
                {
                    g.Rect(r, s, 12, 16).Fill(16774833)
                        .Rect(r - 3, s + 16, 18, 18).Fill(5498623)
                        .Rect(r, s + 34, 12, e == 1 ? 22 : 34).Fill(4103679, 0.85f)
                        .Rect(r + (e == 1 ? 6 : -3), s + (e == 1 ? 62 : 76), 6, 10).Fill(10707199, 0.7f);
                }
            }
        }

        static void BuildButton(Transform parent, string name, float x, float y, float w, float h, float r,
            int fill, int stroke, float strokeWidth, string label, TextStyle style)
        {
            var node = Ui.Node(name, parent, x, y);
            Ui.Shape("bg", node).RoundRect(0, 0, w, h, r).Fill(fill).Stroke(stroke, strokeWidth);
            Ui.Text("label", node, label, style, w / 2f, h / 2f, true);
        }
    }

    /// <summary>The countdown beeps (sine tone with a short attack/release, as the WebAudio original).</summary>
    public static class Beep
    {
        public static AudioClip Create(float frequency, float duration)
        {
            const int rate = 44100;
            int samples = Mathf.CeilToInt(rate * duration);
            var data = new float[samples];
            const float floor = 1e-4f, peak = 0.08f;
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)rate;
                float g;
                if (t < 0.015f) g = floor * Mathf.Pow(peak / floor, t / 0.015f);
                else if (t < duration - 0.03f) g = peak;
                else g = peak * Mathf.Pow(floor / peak, (t - (duration - 0.03f)) / 0.03f);
                data[i] = Mathf.Sin(2f * Mathf.PI * frequency * t) * g;
            }
            var clip = AudioClip.Create($"beep{frequency}", samples, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
