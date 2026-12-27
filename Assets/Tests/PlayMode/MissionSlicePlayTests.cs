using System.Collections;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using Minecraft.Mission.Platform;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using static MissionSlice.Tests.PlayTestSupport;

namespace MissionSlice.Tests
{
    /// <summary>
    /// The resume menu, the cut-off write and the greybox play, on the live scenes.
    /// Saves go to a temp folder; the real save folder is never touched.
    /// </summary>
    public class MissionSlicePlayTests
    {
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

        // ---- resume menu ----

        [UnityTest]
        public IEnumerator Menu_ListsAll20QuitMoments_RC01ToRC20_AllOnScreenAt1280x720()
        {
            yield return OpenMenu();
            ResumeMenu menu = ResumeMenu.Current;

            Assert.That(menu.Entries.Count, Is.EqualTo(20), "menu entries");
            for (int i = 0; i < 20; i++)
            {
                string id = "RC-" + (i + 1).ToString("00");
                string[] columns = ResumeMenu.RowColumns(menu.Entries[i].Quit);
                Assert.That(columns[0], Is.EqualTo(id), "label of row " + (i + 1));
                Assert.That(columns[1], Is.Not.Empty, id + " mission beat");
                Assert.That(columns[2], Is.Not.Empty, id + " zone");
                Assert.That(columns[3], Is.Not.Empty, id + " motion state");

                // No scrolling: every row lies inside the 1280x720 reference screen (the layout is
                // scaled as a whole, so the same holds at 1920x1080), above the buttons, and no
                // two rows overlap.
                Rect row = ResumeMenu.RowRect(i);
                Assert.That(row.xMin >= 0f && row.xMax <= ResumeMenu.ReferenceWidth && row.yMin >= 0f, Is.True, id + " row on screen");
                Assert.That(row.yMax, Is.LessThanOrEqualTo(ResumeMenu.SelectionSummaryRect.yMin), id + " row above the selection line");
                if (i > 0)
                {
                    Assert.That(row.yMin, Is.GreaterThanOrEqualTo(ResumeMenu.RowRect(i - 1).yMax), id + " row below the previous one");
                }
            }

            Assert.That(ResumeMenu.SelectionSummaryRect.yMax, Is.LessThanOrEqualTo(ResumeMenu.ContinueButtonRect.yMin));
            Assert.That(ResumeMenu.ContinueButtonRect.yMax, Is.LessThanOrEqualTo(ResumeMenu.ReferenceHeight));
            Assert.That(ResumeMenu.ContinueLastSaveButtonRect.yMax, Is.LessThanOrEqualTo(ResumeMenu.ReferenceHeight));
            Assert.That(ResumeMenu.ContinueButtonRect.Overlaps(ResumeMenu.ContinueLastSaveButtonRect), Is.False);
            Assert.That(ResumeMenu.ContinueLabel, Is.EqualTo("Continue"));
        }

        [UnityTest]
        public IEnumerator Menu_KeyboardSelection_MovesAndStopsAtTheEnds()
        {
            yield return OpenMenu();
            ResumeMenu menu = ResumeMenu.Current;

            Assert.That(menu.Selected.Id, Is.EqualTo("RC-01"));
            menu.MoveSelection(-1);
            Assert.That(menu.Selected.Id, Is.EqualTo("RC-01"), "up from the first row stays");
            menu.MoveSelection(9);
            Assert.That(menu.Selected.Id, Is.EqualTo("RC-10"));
            menu.Select(19);
            menu.MoveSelection(1);
            Assert.That(menu.Selected.Id, Is.EqualTo("RC-20"), "down from the last row stays");
        }

        [UnityTest]
        public IEnumerator Menu_ContinueLastSave_IsDisabledWithoutAValidSave()
        {
            yield return OpenMenu();
            ResumeMenu menu = ResumeMenu.Current;

            Assert.That(menu.LastSaveAvailable, Is.False, "no save file");
            Assert.That(menu.PressContinueLastSave(), Is.False, "pressing the disabled entry does nothing");
            yield return null;
            yield return null;
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(MissionResumeLauncher.MenuSceneName), "still in the menu");

            Directory.CreateDirectory(SavePlatform.SaveDirectory);
            File.WriteAllBytes(LivePath, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13 });
            menu.RefreshLastSaveAvailable();
            Assert.That(menu.LastSaveAvailable, Is.False, "a corrupt save file does not enable it");
        }

        [UnityTest]
        public IEnumerator Menu_ContinueLastSave_ResumesWhatIsInTheSaveFile_AndEscPathReturnsToTheMenu()
        {
            // A save left by an earlier session: RC-13's quit moment.
            ResumeCase saved = ResumeCases.Find("RC-13");
            Assert.That(MissionSaveStore.TrySave(MissionResumeLauncher.ToSaveRecord(saved.Quit)), Is.True);

            yield return OpenMenu();
            ResumeMenu menu = ResumeMenu.Current;
            Assert.That(menu.LastSaveAvailable, Is.True, "a valid save enables Continue last save");
            Assert.That(menu.PressContinueLastSave(), Is.True);

            yield return WaitForMission();
            MissionSliceDirector director = MissionSliceDirector.Current;
            MissionSaveRecord live = director.mission.CaptureSaveRecord("");
            Assert.That(MissionResumeLauncher.ResumedCaseId, Is.EqualTo(MissionResumeLauncher.LastSaveLabel));
            Assert.That(AxesOutOfTolerance(saved.Expected.Position, director.AppliedPosition, AppliedTolerance), Is.Empty, "position");
            Assert.That(live.Health, Is.EqualTo(saved.Expected.Health), "health");
            Assert.That(SetDifference(saved.Expected.LootPickedUp, live.LootPickedUp), Is.Empty, "loot");
            Assert.That(SetDifference(saved.Expected.ChestsOpened, live.ChestsOpened), Is.Empty, "chests");
            Assert.That(SetDifference(saved.Expected.EnemiesDefeated, live.EnemiesDefeated), Is.Empty, "enemies");

            // What Esc does in the mission.
            MissionResumeLauncher.ReturnToMenu();
            yield return WaitUntil(() => ResumeMenu.Current != null, "the menu to come back");
            yield return null;
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(MissionResumeLauncher.MenuSceneName));
            Assert.That(ResumeMenu.Current.Entries.Count, Is.EqualTo(20));
            Assert.That(ResumeMenu.Current.LastSaveAvailable, Is.True, "the save is still there after returning");
        }

        // ---- cut-off write ----

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator CutOffWrite_InTheRunningMission_ThenRelaunch_ResumesTheLastGoodSave()
        {
            // Resume RC-12 and make real progress, so the good save is one the game itself wrote.
            Assert.That(MissionResumeLauncher.ContinueCase(ResumeCases.Find("RC-12").Quit), Is.True);
            yield return WaitForMission();
            MissionSliceDirector director = MissionSliceDirector.Current;
            MissionStateMachine mission = director.mission;

            Assert.That(mission.PickUpLoot("LOOT-06"), Is.True);
            yield return null; // MissionAutosave writes at the end of the frame
            yield return null;
            Assert.That(director.autosave.SaveCount, Is.EqualTo(1), "the good save was written");
            byte[] goodBytes = File.ReadAllBytes(LivePath);
            Assert.That(MissionSaveFormat.TryDeserialize(goodBytes, out MissionSaveRecord good, out string problem), Is.True, problem);
            Assert.That(good.LootPickedUp, Does.Contain("LOOT-06"));
            Vector3 goodPosition = good.Position;

            // The next save is cut off part-way through the write: the process "dies" there.
            SavePlatform.SimulatedCutOffAfterBytes = goodBytes.Length / 2;
            LogAssert.Expect(LogType.Error, new Regex("Save failed at WriteBytes"));
            Assert.That(mission.OpenChest("CHEST-03"), Is.True);
            yield return null;
            yield return null;

            Assert.That(director.autosave.SaveCount, Is.EqualTo(1), "the cut-off save does not count as written");
            Assert.That(File.ReadAllBytes(LivePath), Is.EqualTo(goodBytes), "mission_save.dat is byte for byte the last good save");
            Assert.That(File.Exists(TempPath), Is.True, "the cut-off write leaves mission_save.tmp behind");
            Assert.That(new FileInfo(TempPath).Length, Is.EqualTo(goodBytes.Length / 2), "the temp file is incomplete");

            // Relaunch: the scene loads again from the save folder as the kill left it.
            yield return RelaunchMission();
            director = MissionSliceDirector.Current;
            mission = director.mission;
            MissionSaveRecord live = mission.CaptureSaveRecord("");

            AssertAll(
                () => Assert.That(director.autosave.ResumedFromSave, Is.True, "resumed from a save"),
                () => Assert.That(live.LootPickedUp, Is.EquivalentTo(good.LootPickedUp), "loot of the last good save"),
                () => Assert.That(live.ChestsOpened, Is.EquivalentTo(good.ChestsOpened), "chests of the last good save"),
                () => Assert.That(mission.IsChestOpen("CHEST-03"), Is.False, "the chest opened in the cut-off save is closed again"),
                () => Assert.That(SetDifference(good.ChestsOpened, ChestsShownOpen(director)), Is.Empty, "chests shown open in the scene"),
                () => Assert.That(live.EnemiesDefeated, Is.EquivalentTo(good.EnemiesDefeated), "enemies of the last good save"),
                () => Assert.That(live.Health, Is.EqualTo(good.Health), "health of the last good save"),
                () => Assert.That(AxesOutOfTolerance(goodPosition, director.AppliedPosition, AppliedTolerance), Is.Empty,
                    "position of the last good save"),
                () => Assert.That(File.Exists(TempPath), Is.False, "the incomplete mission_save.tmp was deleted, never swapped in"),
                () => Assert.That(File.ReadAllBytes(LivePath), Is.EqualTo(goodBytes), "mission_save.dat is still the last good save"));
        }
#endif

        // ---- greybox play ----

        [UnityTest]
        public IEnumerator Play_WalkingOffThePitALedge_IsAFall_AndThePitFloorKills()
        {
            Assert.That(MissionResumeLauncher.ContinueCase(ResumeCases.Find("RC-09").Quit), Is.True);
            yield return WaitForMission();
            MissionSliceDirector director = MissionSliceDirector.Current;
            MissionStateMachine mission = director.mission;

            director.player.MoveOverride = TowardsPlusX(director.player);
            yield return WaitUntil(() => mission.Phase == MissionPhase.Falling, "the player to walk off the ledge and fall", 10f);

            Assert.That(mission.IsGrounded, Is.False, "SetGrounded(false) was reported");
            Assert.That(mission.IsNearPit, Is.True, "SetNearPit(true) was reported");
            Assert.That(mission.IsFalling, Is.True);
            Assert.That(mission.MotionState, Is.EqualTo(MissionMotionState.Falling));
            Assert.That(director.ZoneAt(director.player.transform.position), Is.EqualTo("Pit A"));

            yield return WaitUntil(() => mission.Phase == MissionPhase.Dead, "the pit floor contact to be reported", 10f);
            Assert.That(mission.CurrentHealth, Is.EqualTo(0), "ReportPitFloorContact() while Falling kills");
            Assert.That(director.player.transform.position.y, Is.LessThan(-11f), "the player is on the pit floor");
        }

        [UnityTest]
        public IEnumerator Play_SuspendMidFallInPitA_ThenRelaunch_StandsOnSRP03_WithHealthUnchanged()
        {
            Assert.That(MissionResumeLauncher.ContinueCase(ResumeCases.Find("RC-09").Quit), Is.True);
            yield return WaitForMission();
            MissionSliceDirector director = MissionSliceDirector.Current;
            int healthBefore = director.mission.CurrentHealth;

            director.player.MoveOverride = TowardsPlusX(director.player);
            yield return WaitUntil(() => director.mission.Phase == MissionPhase.Falling, "the player to fall", 10f);

            // The platform closes the game mid-fall: the scene's own zone provider names the pit.
            RaiseSuspending(SuspendReason.OtherSuddenShutdown);
            Assert.That(MissionSaveStore.TryLoad(out MissionSaveRecord saved), Is.True);
            Assert.That(saved.MotionState, Is.EqualTo(MissionMotionState.Falling));
            Assert.That(saved.MissionZone, Is.EqualTo("Pit A"), "zone from the scene's zone volumes");

            yield return RelaunchMission();
            director = MissionSliceDirector.Current;
            Assert.That(AxesOutOfTolerance(MissionResume.PitASafePoint, director.AppliedPosition, AppliedTolerance), Is.Empty, "SRP-03");
            Assert.That(director.StandingOnName, Is.EqualTo("SRP-03 Pit A near ledge"));
            Assert.That(director.mission.CurrentHealth, Is.EqualTo(healthBefore), "health unchanged");
            Assert.That(director.mission.Phase, Is.EqualTo(MissionPhase.Exploring));
            Assert.That(director.mission.IsFalling, Is.False);
        }

        [UnityTest]
        public IEnumerator Play_SuspendMidJumpInTheMineshaft_ThenRelaunch_StandsOnTheGroundBelow_NotAtSpawn()
        {
            ResumeCase start = ResumeCases.Find("RC-13");
            Assert.That(MissionResumeLauncher.ContinueCase(start.Quit), Is.True);
            yield return WaitForMission();
            MissionSliceDirector director = MissionSliceDirector.Current;

            director.player.JumpOverride = true;
            yield return WaitUntil(() => director.player.transform.position.y > start.Expected.Position.y + 0.5f, "the jump", 5f);
            Assert.That(director.mission.MotionState, Is.EqualTo(MissionMotionState.Jumping));

            RaiseSuspending(SuspendReason.OtherSuddenShutdown);
            Assert.That(MissionSaveStore.TryLoad(out MissionSaveRecord saved), Is.True);
            Assert.That(saved.MotionState, Is.EqualTo(MissionMotionState.Jumping));
            Assert.That(saved.MissionZone, Is.EqualTo("Mineshaft"));
            Assert.That(saved.Position.y, Is.GreaterThan(start.Expected.Position.y + 0.5f), "the save holds the raw mid-air position");

            yield return RelaunchMission();
            director = MissionSliceDirector.Current;
            Assert.That(AxesOutOfTolerance(start.Expected.Position, director.AppliedPosition, AppliedTolerance), Is.Empty,
                "same X and Z at the height of the mineshaft floor below, from the scene's ground height provider");
        }

        [UnityTest]
        public IEnumerator Play_PickUpLoot_OpenChest_FightAndDefeatAnEnemy_TakeDamage_EachShowsAndSaves()
        {
            Assert.That(MissionResumeLauncher.ContinueCase(ResumeCases.Find("RC-01").Quit), Is.True);
            yield return WaitForMission();
            MissionSliceDirector director = MissionSliceDirector.Current;
            MissionStateMachine mission = director.mission;
            Transform player = director.player.transform;

            // Walk onto the first loot item.
            MissionLootItem sword = director.loot[0];
            player.position = sword.transform.position + new Vector3(0.5f, 0f, 0f);
            yield return WaitUntil(() => mission.IsLootPickedUp("LOOT-01"), "LOOT-01 to be picked up", 5f);
            yield return null;
            Assert.That(sword.IsShownGone, Is.True, "picked-up loot is gone");
            Assert.That(director.autosave.SaveCount, Is.EqualTo(1), "loot pick-up saved");

            // Open the first chest (the E key calls this).
            MissionChest chest = director.chests[0];
            Assert.That(chest.IsShownOpen, Is.False);
            Assert.That(mission.OpenChest(chest.chestId), Is.True);
            yield return null;
            yield return null;
            Assert.That(chest.IsShownOpen, Is.True, "opened chest is shown open");
            Assert.That(director.autosave.SaveCount, Is.EqualTo(2), "chest saved");

            // Step into the first enemy's reach: it engages, the phase becomes Combat, it hits.
            MissionEnemy enemy = director.enemies[0];
            player.position = enemy.transform.position + new Vector3(2f, 0f, 0f);
            yield return WaitUntil(() => mission.Phase == MissionPhase.Combat, "combat to start", 5f);
            Assert.That(mission.EngagedEnemyIds, Is.EquivalentTo(new[] { enemy.enemyId }));
            yield return WaitUntil(() => mission.CurrentHealth < mission.MaxHealth, "the enemy to hit the player", 5f);
            int healthInFight = mission.CurrentHealth;

            director.player.Attack();
            director.player.Attack();
            Assert.That(enemy.IsShownGone, Is.False, "two hits do not defeat it");
            director.player.Attack();
            yield return null;
            yield return null;
            Assert.That(mission.IsEnemyDefeated(enemy.enemyId), Is.True);
            Assert.That(enemy.IsShownGone, Is.True, "defeated enemy is gone");
            Assert.That(mission.Phase, Is.EqualTo(MissionPhase.Exploring), "combat ended");

            // Relaunch: everything above comes back, and shows.
            yield return RelaunchMission();
            director = MissionSliceDirector.Current;
            Assert.That(director.mission.CurrentHealth, Is.EqualTo(healthInFight), "the health the fight cost");
            Assert.That(LootShownGone(director), Is.EquivalentTo(new[] { "LOOT-01" }));
            Assert.That(ChestsShownOpen(director), Is.EquivalentTo(new[] { "CHEST-01" }));
            Assert.That(EnemiesShownGone(director), Is.EquivalentTo(new[] { "ENEMY-01" }));
        }

        [UnityTest]
        public IEnumerator Play_NoUndefeatedEnemyOrLoot_IsWithinReachOfAnyResumePositionOrSafePoint()
        {
            Assert.That(MissionResumeLauncher.ContinueCase(ResumeCases.Find("RC-01").Quit), Is.True);
            yield return WaitForMission();
            MissionSliceDirector director = MissionSliceDirector.Current;

            Assert.That(director.safeResumePoints.Length, Is.EqualTo(6), "safe resume point markers");
            foreach (ResumeCase resumeCase in ResumeCases.All)
            {
                var undefeated = new System.Collections.Generic.HashSet<string>(MissionStateMachine.EnemyIds);
                undefeated.ExceptWith(resumeCase.Expected.EnemiesDefeated);
                foreach (MissionEnemy enemy in director.enemies)
                {
                    if (undefeated.Contains(enemy.enemyId))
                    {
                        Assert.That(enemy.DistanceTo(resumeCase.Expected.Position), Is.GreaterThan(MissionEnemy.EngageRadius + 1f),
                            enemy.enemyId + " would engage the player resuming " + resumeCase.Id);
                    }

                    foreach (SafeResumePointMarker point in director.safeResumePoints)
                    {
                        Assert.That(enemy.DistanceTo(point.Position), Is.GreaterThan(MissionEnemy.EngageRadius + 1f),
                            enemy.enemyId + " would engage a player standing on " + point.pointId);
                    }
                }

                foreach (MissionLootItem item in director.loot)
                {
                    Assert.That(Vector3.Distance(item.transform.position, resumeCase.Expected.Position),
                        Is.GreaterThan(MissionLootItem.PickUpRadius + 1f),
                        item.lootId + " would be picked up by the player resuming " + resumeCase.Id);
                }
            }
        }

        // ---- helpers ----

        // The movement axes that walk the player along world +X.
        private static Vector2 TowardsPlusX(MissionPlayerController controller)
        {
            Vector3 ahead = new Vector3(controller.forward.x, 0f, controller.forward.z).normalized;
            return new Vector2(ahead.z, ahead.x);
        }

        // SavePlatform.RaiseSuspending is internal; the EditMode tests reach it the same way.
        private static void RaiseSuspending(SuspendReason reason)
        {
            MethodInfo raise = typeof(SavePlatform).GetMethod("RaiseSuspending", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(raise, Is.Not.Null, "SavePlatform.RaiseSuspending");
            raise.Invoke(null, new object[] { reason });
        }
    }
}
