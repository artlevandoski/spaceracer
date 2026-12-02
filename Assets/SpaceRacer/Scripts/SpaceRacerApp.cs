using Board.Core;
using Board.Input;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace SpaceRacer
{
    /// <summary>
    /// Boots Space Racer: builds the letterboxed 1920x1080 stage, feeds Board input to the game,
    /// runs the fixed 60 Hz simulation, plays the race music and registers the Board pause menu.
    /// Ported from the web build's main().
    /// </summary>
    public class SpaceRacerApp : MonoBehaviour
    {
        const float kDesignWidth = 1920f;
        const float kDesignHeight = 1080f;
        const double kStepMs = 1000.0 / 60.0;
        const double kClampMs = 100.0;
        const int kMaxSteps = 6;
        const string kGameName = "Space Racer";

        [Tooltip("Scenery region to start runs in (1 = Orbital Arena). Score starts at (region-1) x 25.")]
        [SerializeField, Min(1)] int m_StartRegion = 1;

        [Tooltip("Treat the editor as a Board device (uses Board contacts from the simulator instead of the mouse).")]
        [SerializeField] bool m_SimulateDeviceInEditor;

        SpaceRacerGame m_Game;
        RectTransform m_Stage;
        AudioSource m_Music;
        bool m_MusicWanted, m_MusicPaused, m_MusicStarted;

        bool m_OnDevice;
        int m_TrackedContactId = -1;
        Vector2? m_DeviceShip;
        int m_DeviceShipGlyph = -1;
        double m_LastShipSeenMs = double.NegativeInfinity;
        Vector2 m_MouseShip = new Vector2(960f, 850f);

        double m_LastMs;
        double m_Accumulator;
        double m_NextMusicCheckMs;

        void Awake()
        {
            Application.targetFrameRate = 60;
            // BoardSupport.enabled is always true in the editor, so only trust it in a player build.
            m_OnDevice = Application.isEditor ? m_SimulateDeviceInEditor : BoardSupport.enabled;

            EnsureCamera();
            BuildCanvas();

            m_Music = gameObject.AddComponent<AudioSource>();
            m_Music.clip = Resources.Load<AudioClip>("SpaceRacer/Audio/Pixel_Velocity_-_Race_Loop");
            m_Music.loop = true;
            m_Music.volume = 0.45f;
            m_Music.playOnAwake = false;

            m_Game = new SpaceRacerGame(m_Stage, gameObject, () => m_OnDevice,
                _ => HideProfileSwitcher(), SetMusic, SetMusicPaused, m_StartRegion);

            if (m_OnDevice)
            {
                RegisterPauseMenu();
                HideProfileSwitcher();
            }

            m_LastMs = Now();

            if (SpaceRacerAutoTest.OutputFolder() != null)
                gameObject.AddComponent<SpaceRacerAutoTest>().app = this;
        }

        void OnDestroy()
        {
            BoardApplication.customPauseScreenButtonPressed -= OnCustomPauseButton;
            BoardApplication.pauseScreenActionReceived -= OnPauseAction;
        }

        void OnApplicationFocus(bool focus)
        {
            if (focus) m_Game?.OnFocusRegained();
        }

        void Update()
        {
            double now = Now();
            m_Accumulator = System.Math.Min(m_Accumulator + (now - m_LastMs), kClampMs);
            m_LastMs = now;

            if (m_OnDevice)
            {
                var contacts = BoardInput.GetActiveContacts();
                if (SelectShipContact(contacts, out var shipContact))
                {
                    m_DeviceShip = ToStage(shipContact.screenPosition);
                    m_DeviceShipGlyph = shipContact.type == BoardContactType.Glyph ? shipContact.glyphId : -1;
                    m_LastShipSeenMs = now;
                }
                if (now - m_LastShipSeenMs > 1500) m_DeviceShip = null;

                foreach (var c in contacts)
                {
                    if (c.type == BoardContactType.Finger && c.phase == BoardContactPhase.Began)
                    {
                        var p = ToStage(c.screenPosition);
                        m_Game.Press(p.x, p.y);
                    }
                }

                m_Game.Render(m_DeviceShip, m_DeviceShip.HasValue && now - m_LastShipSeenMs <= 200,
                    PieceMap.TrailOffset(m_DeviceShipGlyph));
            }
            else
            {
                ReadPointer();
                m_Game.Render(m_MouseShip, true);
            }

            if (now >= m_NextMusicCheckMs)
            {
                m_NextMusicCheckMs = now + 2000;
                TryPlayMusic();
            }

            int steps = 0;
            while (m_Accumulator >= kStepMs && steps < kMaxSteps)
            {
                m_Game.Step((float)(kStepMs / 1000.0));
                m_Accumulator -= kStepMs;
                steps++;
            }
            if (steps == kMaxSteps) m_Accumulator = 0;
        }

        // ---------------- Input ----------------

        /// <summary>
        /// Picks the contact that steers the ship: a racer wedge (keeping the same one while it stays down),
        /// or, when no piece at all is on the Board, the first blob.
        /// </summary>
        bool SelectShipContact(BoardContact[] contacts, out BoardContact chosen)
        {
            BoardContact? firstBlob = null, firstRacer = null;
            bool anyGlyph = false;

            foreach (var c in contacts)
            {
                if (c.phase.IsEndedOrCanceled()) continue;
                if (c.type == BoardContactType.Glyph)
                {
                    anyGlyph = true;
                    if (PieceMap.IsRacer(c.glyphId))
                    {
                        if (c.contactId == m_TrackedContactId)
                        {
                            chosen = c;
                            return true;
                        }
                        firstRacer ??= c;
                    }
                }
                if (c.type == BoardContactType.Blob && firstBlob == null) firstBlob = c;
            }

            var pick = firstRacer ?? (anyGlyph ? null : firstBlob);
            m_TrackedContactId = pick?.contactId ?? -1;
            chosen = pick ?? default;
            return pick.HasValue;
        }

        // Scripted input used by SpaceRacerAutoTest (stage pixels). Null when not testing.
        internal Vector2? testPointer;
        internal readonly System.Collections.Generic.Queue<Vector2> testPresses = new System.Collections.Generic.Queue<Vector2>();

        void ReadPointer()
        {
            if (testPointer.HasValue)
            {
                m_MouseShip = testPointer.Value;
                while (testPresses.Count > 0)
                {
                    var p = testPresses.Dequeue();
                    m_Game.Press(p.x, p.y);
                }
                return;
            }

            var mouse = Mouse.current;
            if (mouse != null)
            {
                m_MouseShip = ToStage(mouse.position.ReadValue());
                if (mouse.leftButton.wasPressedThisFrame) m_Game.Press(m_MouseShip.x, m_MouseShip.y);
            }

            var touch = Touchscreen.current;
            if (touch != null && touch.primaryTouch.press.isPressed)
            {
                m_MouseShip = ToStage(touch.primaryTouch.position.ReadValue());
                if (touch.primaryTouch.press.wasPressedThisFrame) m_Game.Press(m_MouseShip.x, m_MouseShip.y);
            }
        }

        /// <summary>Converts a Unity screen position (origin bottom-left) to stage pixels (origin top-left).</summary>
        static Vector2 ToStage(Vector2 screen)
        {
            float scale = Mathf.Min(Screen.width / kDesignWidth, Screen.height / kDesignHeight);
            float ox = (Screen.width - kDesignWidth * scale) / 2f;
            float oy = (Screen.height - kDesignHeight * scale) / 2f;
            return new Vector2((screen.x - ox) / scale, (Screen.height - screen.y - oy) / scale);
        }

        // ---------------- Music ----------------

        void TryPlayMusic()
        {
            if (!m_MusicWanted || m_MusicPaused || m_Music.clip == null) return;
            if (m_MusicStarted)
            {
                if (!m_Music.isPlaying) m_Music.UnPause();
            }
            else
            {
                m_Music.Play();
                m_MusicStarted = true;
            }
        }

        void SetMusic(bool on)
        {
            m_MusicWanted = on;
            if (!on) m_MusicPaused = false;
            if (on)
            {
                TryPlayMusic();
            }
            else
            {
                m_Music.Stop();
                m_MusicStarted = false;
            }
        }

        void SetMusicPaused(bool paused)
        {
            if (m_MusicPaused == paused) return;
            m_MusicPaused = paused;
            if (paused) m_Music.Pause();
            else TryPlayMusic();
        }

        // ---------------- Board system UI ----------------

        void RegisterPauseMenu()
        {
            try
            {
                BoardApplication.SetPauseScreenContext(
                    applicationName: kGameName,
                    showSaveOptionUponExit: false,
                    customButtons: new[]
                    {
                        new BoardPauseCustomButton("restart", "Restart", BoardPauseButtonIcon.CircularArrow),
                        new BoardPauseCustomButton("return-title", "Return to Title", BoardPauseButtonIcon.LeftArrow),
                    },
                    audioTracks: new[]
                    {
                        new BoardPauseAudioTrack { id = "music", name = "Music", value = Mathf.RoundToInt(m_Music.volume * 100f) },
                    });
                BoardApplication.customPauseScreenButtonPressed += OnCustomPauseButton;
                BoardApplication.pauseScreenActionReceived += OnPauseAction;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[space-racer] The Board menu could not be registered: {e}");
            }
        }

        void ApplyAudioTracks(BoardPauseAudioTrack[] tracks)
        {
            if (tracks == null) return;
            foreach (var t in tracks)
                if (t.id == "music") m_Music.volume = Mathf.Clamp(t.value, 0, 100) / 100f;
        }

        void OnCustomPauseButton(string id, BoardPauseAudioTrack[] tracks)
        {
            ApplyAudioTracks(tracks);
            if (id == "restart") m_Game.Restart();
            else if (id == "return-title") m_Game.ReturnToTitle();
        }

        void OnPauseAction(BoardPauseAction action, BoardPauseAudioTrack[] tracks)
        {
            ApplyAudioTracks(tracks);
            if (action == BoardPauseAction.ExitGameSaved || action == BoardPauseAction.ExitGameUnsaved)
                BoardApplication.Exit();
        }

        void HideProfileSwitcher()
        {
            if (!m_OnDevice) return;
            try { BoardApplication.HideProfileSwitcher(); }
            catch (System.Exception e) { Debug.LogWarning($"[space-racer] The profile switcher could not be changed: {e}"); }
        }

        // ---------------- Setup ----------------

        static double Now() => Time.realtimeSinceStartupAsDouble * 1000.0;

        static void EnsureCamera()
        {
            var cam = Camera.main;
            if (cam == null)
            {
                cam = new GameObject("Main Camera").AddComponent<Camera>();
                cam.tag = "MainCamera";
            }
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Palette.Hex("#101018");
            cam.cullingMask = 0;
        }

        void BuildCanvas()
        {
            var canvasGo = new GameObject("Canvas", typeof(RectTransform));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(kDesignWidth, kDesignHeight);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

            var stageGo = new GameObject("Stage", typeof(RectTransform));
            m_Stage = (RectTransform)stageGo.transform;
            m_Stage.SetParent(canvasGo.transform, false);
            m_Stage.anchorMin = m_Stage.anchorMax = new Vector2(0.5f, 0.5f);
            m_Stage.pivot = new Vector2(0.5f, 0.5f);
            m_Stage.sizeDelta = new Vector2(kDesignWidth, kDesignHeight);
            m_Stage.anchoredPosition = Vector2.zero;
        }
    }

    /// <summary>
    /// Piece Set Model mapping for the "arcade" model: glyphs 4-7 are the racer wedges.
    /// The web SDK numbered glyphs from 1 (5-8); the Unity SDK numbers them from 0
    /// (see the SDK's BoardArcadeShip* simulation icons: pink 4, yellow 5, purple 6, orange 7).
    /// </summary>
    public static class PieceMap
    {
        public static string Describe(int glyphId)
        {
            switch (glyphId)
            {
                case 4: return "pink wedge";
                case 5: return "yellow wedge";
                case 6: return "purple wedge";
                case 7: return "orange wedge";
                default: return null;
            }
        }

        public static bool IsRacer(int glyphId) => Describe(glyphId) != null;

        /// <summary>
        /// Where the engine trail sits relative to each wedge's reported position, in stage pixels
        /// (x right, y down the track). All four wedges are the same shape, but the Board reports
        /// each one's centre at a slightly different spot on the piece. The original used (+24, 0)
        /// for every wedge; these were tuned by eye on a real Board.
        /// </summary>
        public static Vector2 TrailOffset(int glyphId)
        {
            switch (glyphId)
            {
                case 4: return new Vector2(24f, 14f);  // pink
                case 5: return new Vector2(7f, 12f);   // yellow
                case 6: return new Vector2(14f, 21f);  // purple (blue)
                case 7: return new Vector2(14f, 0f);   // orange
                default: return new Vector2(24f, 0f);
            }
        }
    }
}
