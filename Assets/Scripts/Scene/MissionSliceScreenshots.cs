using System;
using System.Collections;
using System.IO;
using Minecraft.Mission.Platform;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MissionSlice
{
    /// <summary>
    /// Screenshots for QA evidence, in any scene of the build.
    ///
    /// F12 saves a PNG of the current frame into "screenshots" under
    /// Application.persistentDataPath and logs the path.
    ///
    /// For an unattended check of a build, the command line
    ///   -missionslice-autoshot &lt;folder&gt; [-missionslice-case RC-10]
    /// saves menu.png (with the case selected, if one is named), then presses the menu's Continue
    /// for that case, saves mission.png two seconds later and quits. It drives the same menu
    /// calls a player does and is inert without the argument. In that mode the mission save is
    /// kept in &lt;folder&gt;/missions, so an unattended check never touches the player's real save.
    /// </summary>
    public sealed class MissionSliceScreenshots : MonoBehaviour
    {
        private const string AutoshotArgument = "-missionslice-autoshot";
        private const string CaseArgument = "-missionslice-case";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            var host = new GameObject(nameof(MissionSliceScreenshots));
            DontDestroyOnLoad(host);
            host.AddComponent<MissionSliceScreenshots>();

            string folder = ArgumentAfter(AutoshotArgument);
            if (folder != null && !Application.isEditor)
            {
                SavePlatform.SaveDirectory = Path.Combine(folder, "missions");
            }
        }

        private void Start()
        {
            string folder = ArgumentAfter(AutoshotArgument);
            if (folder != null && !Application.isEditor)
            {
                StartCoroutine(Autoshot(folder, ArgumentAfter(CaseArgument)));
            }
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.F12))
            {
                string folder = Path.Combine(Application.persistentDataPath, "screenshots");
                Directory.CreateDirectory(folder);
                Capture(Path.Combine(folder, "missionslice-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".png"));
            }
        }

        private static void Capture(string path)
        {
            ScreenCapture.CaptureScreenshot(path);
            Debug.Log("[MissionSlice] Screenshot (" + Screen.width + "x" + Screen.height + "): " + path);
        }

        private static IEnumerator Autoshot(string folder, string caseId)
        {
            Directory.CreateDirectory(folder);
            yield return new WaitForSeconds(1f);

            ResumeMenu menu = ResumeMenu.Current;
            if (menu == null)
            {
                Debug.LogError("[MissionSlice] Autoshot: the build did not start in the resume menu.");
                Application.Quit(1);
                yield break;
            }

            if (caseId != null)
            {
                for (int i = 0; i < menu.Entries.Count; i++)
                {
                    if (menu.Entries[i].Id == caseId)
                    {
                        menu.Select(i);
                    }
                }
            }

            yield return new WaitForSeconds(0.5f);
            Capture(Path.Combine(folder, "menu.png"));
            yield return new WaitForSeconds(0.5f);

            if (caseId != null && menu.Selected.Id == caseId && menu.PressContinue())
            {
                yield return new WaitForSeconds(2f);
                Capture(Path.Combine(folder, "mission.png"));
                Debug.Log("[MissionSlice] Autoshot: scene " + SceneManager.GetActiveScene().name + "\n"
                    + (MissionSliceDirector.Current != null ? MissionHud.PanelText(MissionSliceDirector.Current) : "no mission"));
                yield return new WaitForSeconds(0.5f);
            }

            Application.Quit();
        }

        private static string ArgumentAfter(string name)
        {
            string[] arguments = Environment.GetCommandLineArgs();
            for (int i = 0; i < arguments.Length - 1; i++)
            {
                if (arguments[i] == name)
                {
                    return arguments[i + 1];
                }
            }

            return null;
        }
    }
}
