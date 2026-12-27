using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Minecraft.Mission.Platform;
using NUnit.Framework;
using NUnit.Framework.Interfaces;
using NUnit.Framework.Internal;
using NUnit.Framework.Internal.Builders;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace MissionSlice.Tests
{
    /// <summary>
    /// A [UnityTest] with the exact name it must have in the results file, e.g. "RC-01" (a C#
    /// method cannot be named that). Built as UnityTestAttribute builds a test, plus the name.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class NamedUnityTestAttribute : UnityTestAttribute, ISimpleTestBuilder
    {
        private readonly string name;

        public NamedUnityTestAttribute(string name)
        {
            this.name = name;
        }

        TestMethod ISimpleTestBuilder.BuildFrom(IMethodInfo method, Test suite)
        {
            var parameters = new TestCaseParameters
            {
                ExpectedResult = new object(),
                HasExpectedResult = true,
                TestName = name,
            };

            TestMethod test = new NUnitTestCaseBuilder().BuildTestMethod(method, suite, parameters);
            if (test.parms != null)
            {
                test.parms.HasExpectedResult = false;
            }

            return test;
        }
    }

    /// <summary>
    /// Shared by the PlayMode fixtures: a temp save folder per test (the real save folder is
    /// never touched), scene loading, and the checks every resume test makes.
    /// </summary>
    public static class PlayTestSupport
    {
        public const double AppliedTolerance = 0.001;
        public const double StandingTolerance = 0.1;

        private static int emptySceneCount;

        public static string LivePath => Path.Combine(SavePlatform.SaveDirectory, SavePlatform.LiveSaveFileName);

        public static string TempPath => Path.Combine(SavePlatform.SaveDirectory, SavePlatform.TempSaveFileName);

        public static string UseTempSaveFolder()
        {
            string folder = Path.Combine(Path.GetTempPath(), "missionslice-play-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            SavePlatform.SaveDirectory = folder;
#if UNITY_EDITOR
            SavePlatform.SimulatedCutOffAfterBytes = null;
#endif
            return folder;
        }

        /// <summary>
        /// Unloads the mission and menu scenes first, so nothing is left running that could write
        /// a save, and only then points SavePlatform back at the real save folder.
        /// </summary>
        public static IEnumerator LeaveScenesAndRestoreSaveFolder(string folder)
        {
            Scene empty = SceneManager.CreateScene("AfterMissionSliceTest" + (++emptySceneCount));
            SceneManager.SetActiveScene(empty);

            for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (scene.name == MissionStateMachine.SceneName || scene.name == MissionResumeLauncher.MenuSceneName)
                {
                    yield return SceneManager.UnloadSceneAsync(scene);
                }
            }

            yield return null;

#if UNITY_EDITOR
            SavePlatform.SimulatedCutOffAfterBytes = null;
#endif
            SavePlatform.SaveDirectory = null;
            if (folder != null && Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }
        }

        /// <summary>Loads the resume menu scene and waits until the menu is up.</summary>
        public static IEnumerator OpenMenu()
        {
            SceneManager.LoadScene(MissionResumeLauncher.MenuSceneName);
            yield return WaitUntil(() => ResumeMenu.Current != null, "the resume menu to appear");
            yield return null; // its Start() has run
        }

        /// <summary>Waits until the MissionSlice scene is loaded and its save has been applied.</summary>
        public static IEnumerator WaitForMission()
        {
            yield return WaitUntil(
                () => MissionSliceDirector.Current != null && MissionSliceDirector.Current.Ready,
                "the MissionSlice scene to load and apply its save");
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(MissionStateMachine.SceneName), "active scene");
        }

        /// <summary>
        /// A fresh launch of the mission scene with whatever is in the save folder. Waits for the
        /// old scene to be gone first, so the director found afterwards is the new one.
        /// </summary>
        public static IEnumerator RelaunchMission()
        {
            MissionSliceDirector before = MissionSliceDirector.Current;
            MissionResumeLauncher.ContinueLastSave();
            yield return WaitUntil(
                () => MissionSliceDirector.Current != null && MissionSliceDirector.Current != before
                    && MissionSliceDirector.Current.Ready,
                "the MissionSlice scene to relaunch");
        }

        public static IEnumerator WaitUntil(Func<bool> condition, string what, float timeoutSeconds = 20f)
        {
            float deadline = Time.realtimeSinceStartup + timeoutSeconds;
            while (!condition())
            {
                if (Time.realtimeSinceStartup > deadline)
                {
                    Assert.Fail("Timed out after " + timeoutSeconds + " s waiting for " + what + ".");
                }

                yield return null;
            }
        }

        // ---- checks ----

        /// <summary>
        /// Runs every check even when an earlier one fails, then reports all failures together
        /// (Unity's NUnit is 3.5: no Assert.Multiple).
        /// </summary>
        public static void AssertAll(params TestDelegate[] checks)
        {
            var failures = new List<string>();
            foreach (TestDelegate check in checks)
            {
                try
                {
                    check();
                }
                catch (Exception e)
                {
                    failures.Add(e is AssertionException ? e.Message.Trim() : e.ToString());
                }
            }

            if (failures.Count > 0)
            {
                Assert.Fail(failures.Count + " of " + checks.Length + " checks failed:\n" + string.Join("\n", failures.ToArray()));
            }
        }

        /// <summary>Exact set membership by id. Empty when the sets match, otherwise what is missing and what is extra.</summary>
        public static string SetDifference(IEnumerable<string> expected, IEnumerable<string> actual)
        {
            var missing = new HashSet<string>(expected);
            missing.ExceptWith(actual);
            var unexpected = new HashSet<string>(actual);
            unexpected.ExceptWith(expected);

            var parts = new List<string>();
            if (missing.Count > 0)
            {
                parts.Add("missing " + Show(Sorted(missing)));
            }

            if (unexpected.Count > 0)
            {
                parts.Add("unexpected " + Show(Sorted(unexpected)));
            }

            return string.Join(", ", parts.ToArray());
        }

        /// <summary>Empty when X, Y and Z are each within tolerance, otherwise the axes that are not.</summary>
        public static string AxesOutOfTolerance(Vector3 expected, Vector3 actual, double tolerance)
        {
            var off = new List<string>();
            if (!(Math.Abs((double)actual.x - expected.x) <= tolerance)) off.Add("X");
            if (!(Math.Abs((double)actual.y - expected.y) <= tolerance)) off.Add("Y");
            if (!(Math.Abs((double)actual.z - expected.z) <= tolerance)) off.Add("Z");
            return string.Join(", ", off.ToArray());
        }

        /// <summary>Ids of the chests the scene shows open.</summary>
        public static string[] ChestsShownOpen(MissionSliceDirector director)
        {
            var ids = new List<string>();
            foreach (MissionChest chest in director.chests)
            {
                if (chest.IsShownOpen) ids.Add(chest.chestId);
            }

            return ids.ToArray();
        }

        /// <summary>Ids of the enemies the scene no longer shows.</summary>
        public static string[] EnemiesShownGone(MissionSliceDirector director)
        {
            var ids = new List<string>();
            foreach (MissionEnemy enemy in director.enemies)
            {
                if (enemy.IsShownGone) ids.Add(enemy.enemyId);
            }

            return ids.ToArray();
        }

        /// <summary>Ids of the loot items the scene no longer shows.</summary>
        public static string[] LootShownGone(MissionSliceDirector director)
        {
            var ids = new List<string>();
            foreach (MissionLootItem item in director.loot)
            {
                if (item.IsShownGone) ids.Add(item.lootId);
            }

            return ids.ToArray();
        }

        public static string[] Ids<T>(T[] objects, Func<T, string> id)
        {
            var ids = new string[objects.Length];
            for (int i = 0; i < objects.Length; i++)
            {
                ids[i] = id(objects[i]);
            }

            return ids;
        }

        public static string[] Sorted(IEnumerable<string> ids)
        {
            var list = new List<string>(ids);
            list.Sort(StringComparer.Ordinal);
            return list.ToArray();
        }

        public static string Show(string[] ids)
        {
            return ids == null ? "null" : "[" + string.Join(", ", ids) + "]";
        }

        public static string Show(Vector3 p)
        {
            return "(" + p.x + ", " + p.y + ", " + p.z + ")";
        }
    }
}
