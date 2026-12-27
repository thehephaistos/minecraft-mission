using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using static MissionSlice.Tests.PlayTestSupport;

namespace MissionSlice.Tests
{
    /// <summary>
    /// The 20 resume cases, RC-01 to RC-20, run on the live game.
    ///
    /// Each test opens the resume menu scene, selects its case and calls the menu's Continue
    /// (ResumeMenu.PressContinue): the quit moment is written as a mission save and the
    /// MissionSlice scene is loaded, where MissionAutosave loads and resolves it. The checks are
    /// then made on the running scene.
    ///
    /// Quit moments and expected values are ResumeCases.All, the same objects the EditMode
    /// ResumeCaseTests and the menu use. The only values typed here are the two safe resume
    /// point names the state panel must show for the pit-fall cases.
    ///
    /// Saves go to a temp folder; the real save folder is never touched.
    /// </summary>
    public class ResumeCasePlayTests
    {
        // The safe resume point the state panel names once the case has resumed; "" for none.
        private static readonly Dictionary<string, string> PanelSafePoint = new Dictionary<string, string>
        {
            { "RC-10", "SRP-03 Pit A near ledge" },
            { "RC-17", "SRP-05 Pit B rim ledge" },
        };

        private string saveFolder;

        [SetUp]
        public void SetUp()
        {
            saveFolder = UseTempSaveFolder();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return LeaveScenesAndRestoreSaveFolder(saveFolder);
        }

        [NamedUnityTest("RC-01")]
        public IEnumerator RC_01()
        {
            return RunCase("RC-01");
        }

        [NamedUnityTest("RC-02")]
        public IEnumerator RC_02()
        {
            return RunCase("RC-02");
        }

        [NamedUnityTest("RC-03")]
        public IEnumerator RC_03()
        {
            return RunCase("RC-03");
        }

        [NamedUnityTest("RC-04")]
        public IEnumerator RC_04()
        {
            return RunCase("RC-04");
        }

        [NamedUnityTest("RC-05")]
        public IEnumerator RC_05()
        {
            return RunCase("RC-05");
        }

        [NamedUnityTest("RC-06")]
        public IEnumerator RC_06()
        {
            return RunCase("RC-06");
        }

        [NamedUnityTest("RC-07")]
        public IEnumerator RC_07()
        {
            return RunCase("RC-07");
        }

        [NamedUnityTest("RC-08")]
        public IEnumerator RC_08()
        {
            return RunCase("RC-08");
        }

        [NamedUnityTest("RC-09")]
        public IEnumerator RC_09()
        {
            return RunCase("RC-09");
        }

        [NamedUnityTest("RC-10")]
        public IEnumerator RC_10()
        {
            return RunCase("RC-10");
        }

        [NamedUnityTest("RC-11")]
        public IEnumerator RC_11()
        {
            return RunCase("RC-11");
        }

        [NamedUnityTest("RC-12")]
        public IEnumerator RC_12()
        {
            return RunCase("RC-12");
        }

        [NamedUnityTest("RC-13")]
        public IEnumerator RC_13()
        {
            return RunCase("RC-13");
        }

        [NamedUnityTest("RC-14")]
        public IEnumerator RC_14()
        {
            return RunCase("RC-14");
        }

        [NamedUnityTest("RC-15")]
        public IEnumerator RC_15()
        {
            return RunCase("RC-15");
        }

        [NamedUnityTest("RC-16")]
        public IEnumerator RC_16()
        {
            return RunCase("RC-16");
        }

        [NamedUnityTest("RC-17")]
        public IEnumerator RC_17()
        {
            return RunCase("RC-17");
        }

        [NamedUnityTest("RC-18")]
        public IEnumerator RC_18()
        {
            return RunCase("RC-18");
        }

        [NamedUnityTest("RC-19")]
        public IEnumerator RC_19()
        {
            return RunCase("RC-19");
        }

        [NamedUnityTest("RC-20")]
        public IEnumerator RC_20()
        {
            return RunCase("RC-20");
        }

        private static IEnumerator RunCase(string id)
        {
            ResumeCase resumeCase = ResumeCases.Find(id);
            Assert.That(resumeCase, Is.Not.Null, id + ": no such resume case");
            ResumeState expected = resumeCase.Expected;

            // ---- pick the case in the menu and press Continue ----
            yield return OpenMenu();
            ResumeMenu menu = ResumeMenu.Current;
            int row = -1;
            for (int i = 0; i < menu.Entries.Count; i++)
            {
                if (menu.Entries[i].Id == id)
                {
                    row = i;
                }
            }

            Assert.That(row, Is.GreaterThanOrEqualTo(0), id + ": not listed in the resume menu");
            menu.Select(row);
            Assert.That(menu.Selected.Id, Is.EqualTo(id), "selected menu entry");
            Assert.That(menu.PressContinue(), Is.True, id + ": Continue could not write the save");

            yield return WaitForMission();
            MissionSliceDirector director = MissionSliceDirector.Current;
            MissionStateMachine mission = director.mission;
            Transform player = director.player.transform;

            // ---- right after the resume was applied ----
            MissionSaveRecord live = mission.CaptureSaveRecord("");
            string panel = MissionHud.PanelText(director);
            string expectedSafePoint = PanelSafePoint.TryGetValue(id, out string named) ? named : "";

            AssertAll(
                () => Assert.That(director.autosave.ResumedFromSave, Is.True,
                    id + " 0. the mission resumed from the save the menu wrote"),
                () => Assert.That(SetDifference(expected.LootPickedUp, live.LootPickedUp), Is.Empty,
                    id + " 1. loot picked up: expected exactly " + Show(expected.LootPickedUp) + ", got " + Show(live.LootPickedUp)),
                () => Assert.That(SetDifference(expected.ChestsOpened, live.ChestsOpened), Is.Empty,
                    id + " 2. chests opened: expected exactly " + Show(expected.ChestsOpened) + ", got " + Show(live.ChestsOpened)),
                () => Assert.That(SetDifference(expected.EnemiesDefeated, live.EnemiesDefeated), Is.Empty,
                    id + " 3. enemies defeated: expected exactly " + Show(expected.EnemiesDefeated) + ", got " + Show(live.EnemiesDefeated)),
                () => Assert.That(mission.CurrentHealth, Is.EqualTo(expected.Health),
                    id + " 4. health"),
                () => Assert.That(AxesOutOfTolerance(expected.Position, director.AppliedPosition, AppliedTolerance), Is.Empty,
                    id + " 5a. resume position as applied: expected " + Show(expected.Position) + ", got "
                       + Show(director.AppliedPosition) + " (each axis within " + AppliedTolerance + ")"),
                () => Assert.That(AxesOutOfTolerance(expected.Position, player.position, AppliedTolerance), Is.Empty,
                    id + " 5b. player position on the first frames: expected " + Show(expected.Position) + ", got "
                       + Show(player.position) + " (each axis within " + AppliedTolerance + ")"),

                // The scene objects, by id: all 8 chests, all 12 enemies, all 10 loot items.
                () => Assert.That(SetDifference(MissionStateMachine.ChestIds, Ids(director.chests, c => c.chestId)), Is.Empty,
                    id + " 6a. the scene has one chest object per chest id"),
                () => Assert.That(SetDifference(expected.ChestsOpened, ChestsShownOpen(director)), Is.Empty,
                    id + " 6b. chests shown open in the scene: expected exactly " + Show(expected.ChestsOpened)
                       + ", got " + Show(ChestsShownOpen(director))),
                () => Assert.That(SetDifference(MissionStateMachine.EnemyIds, Ids(director.enemies, e => e.enemyId)), Is.Empty,
                    id + " 6c. the scene has one enemy object per enemy id"),
                () => Assert.That(SetDifference(expected.EnemiesDefeated, EnemiesShownGone(director)), Is.Empty,
                    id + " 6d. enemies gone from the scene: expected exactly " + Show(expected.EnemiesDefeated)
                       + ", got " + Show(EnemiesShownGone(director))),
                () => Assert.That(SetDifference(MissionStateMachine.LootIds, Ids(director.loot, l => l.lootId)), Is.Empty,
                    id + " 6e. the scene has one loot object per loot id"),
                () => Assert.That(SetDifference(expected.LootPickedUp, LootShownGone(director)), Is.Empty,
                    id + " 6f. loot gone from the scene: expected exactly " + Show(expected.LootPickedUp)
                       + ", got " + Show(LootShownGone(director))),

                () => Assert.That(mission.Phase != MissionPhase.Dead && mission.CurrentHealth > 0, Is.EqualTo(expected.IsAlive),
                    id + " 7a. alive"),
                () => Assert.That(mission.Phase, Is.EqualTo(expected.Phase), id + " 7b. phase"),
                () => Assert.That(mission.EngagedEnemyIds, Is.EquivalentTo(expected.EngagedEnemies),
                    id + " 7c. no enemy engaged, got " + Show(mission.EngagedEnemyIds)),
                () => Assert.That(mission.IsFalling, Is.EqualTo(expected.IsFalling), id + " 7d. not falling"),

                () => Assert.That(MissionResumeLauncher.ResumedCaseId, Is.EqualTo(id), id + " 8a. resumed case id"),
                () => Assert.That(panel, Does.Contain("Resumed case: " + id), id + " 8b. the state panel names the case"),
                () => Assert.That(director.StandingOnName, Is.EqualTo(expectedSafePoint),
                    id + " 8c. safe resume point the player stands on"),
                () => Assert.That(panel, Does.Contain("Safe resume point: "
                        + (expectedSafePoint.Length > 0 ? expectedSafePoint : MissionHud.NotOnSafePoint) + "\n"),
                    id + " 8d. the state panel names the safe resume point"));

            // ---- a separate check: one second of the game running, and the player is still standing there ----
            yield return new WaitForSeconds(1f);

            MissionSaveRecord later = mission.CaptureSaveRecord("");
            AssertAll(
                () => Assert.That(director.player.IsGrounded && mission.IsGrounded, Is.True,
                    id + " 9a. grounded after one second"),
                () => Assert.That(AxesOutOfTolerance(expected.Position, player.position, StandingTolerance), Is.Empty,
                    id + " 9b. still standing at the resume position after one second: expected " + Show(expected.Position)
                       + ", got " + Show(player.position) + " (each axis within " + StandingTolerance + ")"),
                () => Assert.That(mission.Phase, Is.EqualTo(MissionPhase.Exploring), id + " 9c. still Exploring after one second"),
                () => Assert.That(mission.EngagedEnemyIds, Is.Empty,
                    id + " 9d. no enemy engaged after one second, got " + Show(mission.EngagedEnemyIds)),
                () => Assert.That(mission.IsFalling, Is.False, id + " 9e. not falling after one second"),
                () => Assert.That(later.Health, Is.EqualTo(expected.Health), id + " 9f. health unchanged after one second"),
                () => Assert.That(SetDifference(expected.LootPickedUp, later.LootPickedUp), Is.Empty,
                    id + " 9g. loot unchanged after one second, got " + Show(later.LootPickedUp)),
                () => Assert.That(SetDifference(expected.ChestsOpened, later.ChestsOpened), Is.Empty,
                    id + " 9h. chests unchanged after one second, got " + Show(later.ChestsOpened)),
                () => Assert.That(SetDifference(expected.EnemiesDefeated, later.EnemiesDefeated), Is.Empty,
                    id + " 9i. enemies unchanged after one second, got " + Show(later.EnemiesDefeated)));
        }
    }
}
