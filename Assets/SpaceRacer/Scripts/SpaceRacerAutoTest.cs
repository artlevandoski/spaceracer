using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace SpaceRacer
{
    /// <summary>
    /// Opt-in smoke test for desktop builds: launch with <c>-autotest &lt;folder&gt;</c> and the game
    /// plays itself through every screen with scripted input, saving a screenshot of each, then quits.
    /// Does nothing unless that argument is present.
    /// </summary>
    public class SpaceRacerAutoTest : MonoBehaviour
    {
        internal SpaceRacerApp app;
        string m_Folder;

        public static string OutputFolder()
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "-autotest") return args[i + 1];
            return null;
        }

        IEnumerator Start()
        {
            m_Folder = OutputFolder();
            Directory.CreateDirectory(m_Folder);
            app.testPointer = new Vector2(960, 500);

            yield return Wait(2f);
            yield return Shot("01_title");

            app.testPresses.Enqueue(new Vector2(200, 80));      // open preview profile list
            yield return Wait(0.5f);
            yield return Shot("02_profile_list");
            app.testPresses.Enqueue(new Vector2(100, 145 + 110)); // choose "Ben"
            yield return Wait(0.5f);

            app.testPresses.Enqueue(new Vector2(960, 720));      // START RUN
            yield return Wait(1f);
            yield return Shot("03_waiting_for_ship");

            app.testPointer = new Vector2(960, 930);             // into the starting area
            yield return Wait(1.5f);
            yield return Shot("04_countdown");
            yield return Wait(2.3f);
            yield return Shot("05_go");
            yield return Wait(1.5f);
            yield return Shot("06_racing");

            app.testPointer = new Vector2(960, 600);             // above the glowing area -> paused
            yield return Wait(1f);
            yield return Shot("07_paused_off_track");
            app.testPointer = new Vector2(960, 930);

            // Dodge: weave between lanes, capturing a few frames until a crash ends the run.
            float[] lanes = { 680f, 1240f, 960f };
            for (int i = 0; i < 24; i++)
            {
                app.testPointer = new Vector2(lanes[i % 3], 930);
                yield return Wait(0.5f);
                if (i % 6 == 5) yield return Shot($"08_race_{i:00}");
            }

            app.testPointer = new Vector2(560, 930);             // off the track edge -> crash
            yield return Wait(0.1f);
            yield return Shot("09_crash_shake");
            yield return Wait(1.2f);
            yield return Shot("10_run_complete");

            app.testPresses.Enqueue(new Vector2(960, 797));      // CHANGE PLAYER
            yield return Wait(1f);
            yield return Shot("11_back_to_title");

            Application.Quit();
        }

        static IEnumerator Wait(float s) => new WaitForSecondsRealtime(s);

        IEnumerator Shot(string name)
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(m_Folder, name + ".png"));
            yield return null;
        }
    }
}
