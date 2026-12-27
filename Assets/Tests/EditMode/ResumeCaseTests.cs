using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace MissionSlice.Tests
{
    /// <summary>
    /// The 20 resume cases for the MissionSlice mission, RC-01 to RC-20.
    ///
    /// Each case is one moment where a player quit (a row of the "Quit Moments" sheet of
    /// "Mission Slice Quit Moments Capture.xlsx", held in full in MissionSlice.ResumeCases) and the exact state that
    /// must come back on relaunch. Every row, Switch sleep included, is treated as: the game was
    /// closed, then relaunched.
    ///
    /// Expected values:
    ///   Loot, chests, enemies defeated, health: exactly as recorded.
    ///   Position, by Motion State:
    ///     Grounded, In Combat, Opening Chest: the recorded position.
    ///     Falling: the pit's fixed safe point, SRP-03 (58, 10, 22) for Pit A, SRP-05 (132, 4, 62) for Pit B.
    ///     Jumping: recorded X and Z at the rope bridge deck height, Y = 18.
    ///   State: alive, phase Exploring, no enemy engaged, not falling.
    ///
    /// SRP-01, SRP-02, SRP-04 and SRP-06 apply only when the row itself proves their "Use When"
    /// condition. No row does. Cases where the row points at such a condition without settling
    /// it carry the category "OpenQuestion" and a comment saying what is missing.
    ///
    /// MissionResume.Resolve implements these rules; all 20 are expected to pass.
    /// </summary>
    public class ResumeCaseTests
    {
        private const string OpenQuestion = "OpenQuestion";
        private const double PositionTolerance = 0.001;

        [TestCaseSource(nameof(Cases))]
        public void Resume(QuitMoment quit, ResumeState expected)
        {
            string id = quit.Id;

            // A throw inside Resolve (today: NotImplementedException) is turned into an assertion
            // failure of this test, not left to the runner as an unhandled error.
            ResumeState actual = null;
            Assert.DoesNotThrow(
                () => actual = MissionResume.Resolve(quit),
                id + ": MissionResume.Resolve threw instead of returning a resume state");
            Assert.That(actual, Is.Not.Null, id + ": MissionResume.Resolve returned null");

            AssertAll(
                () => Assert.That(
                    SetDifference(expected.LootPickedUp, actual.LootPickedUp), Is.Empty,
                    id + " 1. loot picked up: expected exactly " + Show(expected.LootPickedUp)
                       + ", got " + Show(actual.LootPickedUp)),
                () => Assert.That(
                    SetDifference(expected.ChestsOpened, actual.ChestsOpened), Is.Empty,
                    id + " 2. chests opened: expected exactly " + Show(expected.ChestsOpened)
                       + ", got " + Show(actual.ChestsOpened)),
                () => Assert.That(
                    SetDifference(expected.EnemiesDefeated, actual.EnemiesDefeated), Is.Empty,
                    id + " 3. enemies defeated: expected exactly " + Show(expected.EnemiesDefeated)
                       + ", got " + Show(actual.EnemiesDefeated)),
                () => Assert.That(
                    actual.Health, Is.EqualTo(expected.Health),
                    id + " 4. health: expected " + expected.Health + ", got " + actual.Health),
                () => Assert.That(
                    AxesOutOfTolerance(expected.Position, actual.Position), Is.Empty,
                    id + " 5. position: expected " + Show(expected.Position) + ", got " + Show(actual.Position)
                       + " (each axis within " + PositionTolerance + ")"),
                () => Assert.That(
                    ShowState(actual), Is.EqualTo(ShowState(expected)),
                    id + " 6. state: expected " + ShowState(expected) + ", got " + ShowState(actual)));
        }

        public static IEnumerable<TestCaseData> Cases()
        {
            // The case data lives in Assets/Scripts/ResumeCases.cs (MissionSlice.ResumeCases), the one
            // copy shared with the resume menu and the PlayMode resume tests. Each test is named by
            // its Resume Case ID.
            foreach (ResumeCase resumeCase in ResumeCases.All)
            {
                var data = new TestCaseData(resumeCase.Quit, resumeCase.Expected).SetName(resumeCase.Id);
                if (resumeCase.OpenQuestion)
                {
                    data.SetCategory(OpenQuestion);
                }

                yield return data;
            }
        }

        // ---- helpers ----

        /// <summary>
        /// Runs every check even when an earlier one fails, then reports all failures together.
        ///
        /// Assert.Multiple arrived in NUnit 3.6; the NUnit shipped with the Unity Test Framework
        /// (com.unity.ext.nunit) is based on 3.5, where it does not exist. Where the project's
        /// NUnit does have it, define RESUME_CASES_ASSERT_MULTIPLE to use it instead of the loop.
        /// </summary>
        private static void AssertAll(params TestDelegate[] checks)
        {
#if RESUME_CASES_ASSERT_MULTIPLE
            Assert.Multiple(() =>
            {
                foreach (TestDelegate check in checks)
                {
                    check();
                }
            });
#else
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
                Assert.Fail(
                    failures.Count + " of " + checks.Length + " checks failed:\n"
                    + string.Join("\n", failures.ToArray()));
            }
#endif
        }

        /// <summary>Exact set membership. Empty when the sets match, otherwise what is missing and what is extra.</summary>
        private static string SetDifference(string[] expected, string[] actual)
        {
            if (actual == null)
            {
                return "list is null";
            }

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
        private static string AxesOutOfTolerance(Vector3 expected, Vector3 actual)
        {
            var off = new List<string>();
            if (!(Math.Abs((double)actual.x - expected.x) <= PositionTolerance))
            {
                off.Add("X");
            }

            if (!(Math.Abs((double)actual.y - expected.y) <= PositionTolerance))
            {
                off.Add("Y");
            }

            if (!(Math.Abs((double)actual.z - expected.z) <= PositionTolerance))
            {
                off.Add("Z");
            }

            return string.Join(", ", off.ToArray());
        }

        private static string ShowState(ResumeState state)
        {
            return "alive=" + state.IsAlive
                + ", phase=" + state.Phase
                + ", engagedEnemies=" + Show(state.EngagedEnemies)
                + ", falling=" + state.IsFalling;
        }

        private static string[] Sorted(HashSet<string> ids)
        {
            var list = new List<string>(ids);
            list.Sort(StringComparer.Ordinal);
            return list.ToArray();
        }

        private static string Show(string[] ids)
        {
            return ids == null ? "null" : "[" + string.Join(", ", ids) + "]";
        }

        private static string Show(Vector3 p)
        {
            return "(" + p.x + ", " + p.y + ", " + p.z + ")";
        }
    }
}
