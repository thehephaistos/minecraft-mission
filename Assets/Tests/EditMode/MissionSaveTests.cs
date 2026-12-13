using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using Minecraft.Mission.Platform;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Debug = UnityEngine.Debug;

namespace MissionSlice.Tests
{
    /// <summary>
    /// Crash-safe saving, loading, autosave moments and suspend saves for the MissionSlice mission.
    ///
    /// Every test writes real files through SavePlatform into a fresh temp folder.
    ///
    /// No game loop is needed: MissionStateMachine.Update() (which reads Input and Time) is never
    /// called. Phases are driven through the public TransitionTo/SetGrounded/SetNearPit, and
    /// MissionAutosave through its public Begin/Tick/End, which are all Start/LateUpdate/OnDestroy do.
    /// Awake() does not run for a plain MonoBehaviour in EditMode, so the fixture invokes it by
    /// reflection; SavePlatform.RaiseSuspending is internal and is reached the same way.
    /// </summary>
    public class MissionSaveTests
    {
        private const float Frame = 1f / 60f;
        private const double SuspendBudgetSeconds = 0.5;   // tightest budget in SavePlatform
        private const double WellInsideBudgetSeconds = 0.25;

        private static readonly Vector3 Spawn = new Vector3(12f, 64f, -8f); // MissionStateMachine default
        private const int MaxHealth = 20;

        private string saveDirectory;
        private readonly List<GameObject> created = new List<GameObject>();
        private readonly List<MissionAutosave> autosaves = new List<MissionAutosave>();

        [SetUp]
        public void SetUp()
        {
            saveDirectory = Path.Combine(Path.GetTempPath(), "missionslice-save-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(saveDirectory);
            SavePlatform.SaveDirectory = saveDirectory;
            SavePlatform.SimulatedCutOffAfterBytes = null;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (MissionAutosave autosave in autosaves)
            {
                autosave.End();
            }

            autosaves.Clear();

            foreach (GameObject go in created)
            {
                UnityEngine.Object.DestroyImmediate(go);
            }

            created.Clear();

            SavePlatform.SimulatedCutOffAfterBytes = null;
            SavePlatform.SaveDirectory = null;

            if (Directory.Exists(saveDirectory))
            {
                Directory.Delete(saveDirectory, true);
            }
        }

        // ---- save and load ----

        [Test]
        public void SaveThenLoad_ReturnsTheSameRecord()
        {
            MissionSaveRecord saved = SampleRecord();

            Assert.That(MissionSaveStore.TrySave(saved), Is.True, "save");
            Assert.That(MissionSaveStore.TryLoad(out MissionSaveRecord loaded), Is.True, "load");

            AssertSameRecord(saved, loaded);
            Assert.That(File.Exists(TempPath), Is.False, "no temp file is left after a good save");
        }

        [Test]
        public void SaveBytes_StartWithVersion_CarryLength_AndChecksum()
        {
            byte[] bytes = MissionSaveFormat.Serialize(SampleRecord());

            Assert.That(BitConverter.ToUInt32(bytes, 0), Is.EqualTo(MissionSaveFormat.CurrentVersion), "version at byte 0");
            Assert.That(BitConverter.ToInt32(bytes, 4), Is.EqualTo(bytes.Length), "total length at byte 4");
            Assert.That(
                BitConverter.ToUInt32(bytes, bytes.Length - 4),
                Is.EqualTo(MissionSaveFormat.Crc32(bytes, 0, bytes.Length - 4)),
                "CRC-32 of everything before it, in the last 4 bytes");
            // "123456789" -> 0xCBF43926 is the standard CRC-32 check value.
            byte[] check = System.Text.Encoding.ASCII.GetBytes("123456789");
            Assert.That(MissionSaveFormat.Crc32(check, 0, check.Length), Is.EqualTo(0xCBF43926u), "CRC-32 check value");
        }

        // ---- shutdown in the middle of a write ----

        [TestCase("zero bytes")]
        [TestCase("half")]
        [TestCase("one byte short")]
        public void SecondSaveCutOff_FirstSaveStillLoadsIntact_AndTempIsRemoved(string cutOffPoint)
        {
            MissionSaveRecord first = SampleRecord();
            Assert.That(MissionSaveStore.TrySave(first), Is.True, "first save");
            byte[] firstBytes = File.ReadAllBytes(LivePath);

            MissionSaveRecord second = SampleRecord();
            second.Health = 3;
            second.LootPickedUp = new[] { "LOOT-01", "LOOT-02", "LOOT-03", "LOOT-04" };
            second.Position = new Vector3(99f, 3f, 40f);
            int cutOffBytes = CutOffBytes(cutOffPoint, MissionSaveFormat.Serialize(second).Length);

            SavePlatform.SimulatedCutOffAfterBytes = cutOffBytes;
            LogAssert.Expect(LogType.Error, new Regex("Save failed at WriteBytes"));
            Assert.That(MissionSaveStore.TrySave(second), Is.False, "the cut-off save reports failure");

            Assert.That(File.ReadAllBytes(LivePath), Is.EqualTo(firstBytes), "live file is byte-for-byte the first save");
            Assert.That(File.Exists(TempPath), Is.True, "the cut-off write leaves a temp file behind");
            Assert.That(new FileInfo(TempPath).Length, Is.EqualTo(cutOffBytes), "temp file holds only the bytes written before the cut");

            Assert.That(MissionSaveStore.TryLoad(out MissionSaveRecord loaded), Is.True, "load after the cut-off");
            AssertSameRecord(first, loaded);
            Assert.That(File.Exists(TempPath), Is.False, "load removes the leftover temp file");
            Assert.That(File.ReadAllBytes(LivePath), Is.EqualTo(firstBytes), "load does not touch the live file");
        }

        [TestCase("zero bytes")]
        [TestCase("half")]
        [TestCase("one byte short")]
        public void VeryFirstSaveCutOff_LeavesNoLiveFile_AndLoadsAsFresh(string cutOffPoint)
        {
            MissionSaveRecord record = SampleRecord();
            SavePlatform.SimulatedCutOffAfterBytes = CutOffBytes(cutOffPoint, MissionSaveFormat.Serialize(record).Length);

            LogAssert.Expect(LogType.Error, new Regex("Save failed at WriteBytes"));
            Assert.That(MissionSaveStore.TrySave(record), Is.False, "the cut-off save reports failure");

            Assert.That(File.Exists(LivePath), Is.False, "no live file after a cut-off first save");
            Assert.That(MissionSaveStore.TryLoad(out MissionSaveRecord loaded), Is.False, "nothing to load");
            Assert.That(loaded, Is.Null);
            Assert.That(File.Exists(TempPath), Is.False, "load removes the leftover temp file");
            Assert.That(File.Exists(LivePath), Is.False, "load never promotes a temp file");

            Mission mission = NewMission();
            mission.Autosave.Begin();
            Assert.That(mission.Autosave.ResumedFromSave, Is.False);
            AssertFresh(mission);
        }

        [Test]
        public void SaveAfterACutOff_WorksAgain()
        {
            Assert.That(MissionSaveStore.TrySave(SampleRecord()), Is.True);
            SavePlatform.SimulatedCutOffAfterBytes = 5;
            LogAssert.Expect(LogType.Error, new Regex("Save failed at WriteBytes"));
            Assert.That(MissionSaveStore.TrySave(SampleRecord()), Is.False);

            // No load in between: the stale temp file is simply overwritten by the next save.
            MissionSaveRecord third = SampleRecord();
            third.Health = 1;
            Assert.That(MissionSaveStore.TrySave(third), Is.True);
            Assert.That(MissionSaveStore.TryLoad(out MissionSaveRecord loaded), Is.True);
            AssertSameRecord(third, loaded);
        }

        // ---- corrupted live file ----

        [Test]
        public void CorruptedLiveFile_FlippedByte_LoadsAsFresh()
        {
            Assert.That(MissionSaveStore.TrySave(SampleRecord()), Is.True);
            byte[] good = File.ReadAllBytes(LivePath);

            // Through the real file, for a byte in the header, the payload and the checksum.
            foreach (int index in new[] { 0, 5, good.Length / 2, good.Length - 1 })
            {
                byte[] bad = (byte[])good.Clone();
                bad[index] ^= 0xFF;
                File.WriteAllBytes(LivePath, bad);
                Assert.That(MissionSaveStore.TryLoad(out MissionSaveRecord loaded), Is.False, "flipped byte " + index);
                Assert.That(loaded, Is.Null, "flipped byte " + index);
            }

            // Every single byte, and every single bit, straight through the parser.
            var accepted = new List<string>();
            for (int index = 0; index < good.Length; index++)
            {
                for (int mask = 1; mask <= 0x100; mask <<= 1)
                {
                    byte[] bad = (byte[])good.Clone();
                    bad[index] ^= mask == 0x100 ? (byte)0xFF : (byte)mask;
                    if (MissionSaveFormat.TryDeserialize(bad, out _, out _))
                    {
                        accepted.Add(index + "^" + mask.ToString("X"));
                    }
                }
            }

            Assert.That(accepted, Is.Empty, "corruptions that were accepted as a valid save");

            Mission mission = NewMission();
            File.WriteAllBytes(LivePath, Flip(good, good.Length / 2));
            mission.Autosave.Begin();
            Assert.That(mission.Autosave.ResumedFromSave, Is.False);
            AssertFresh(mission);
        }

        [Test]
        public void CorruptedLiveFile_Truncated_LoadsAsFresh()
        {
            Assert.That(MissionSaveStore.TrySave(SampleRecord()), Is.True);
            byte[] good = File.ReadAllBytes(LivePath);

            foreach (int length in new[] { 1, 7, 11, good.Length / 2, good.Length - 1 })
            {
                File.WriteAllBytes(LivePath, Take(good, length));
                Assert.That(MissionSaveStore.TryLoad(out MissionSaveRecord loaded), Is.False, "truncated to " + length);
                Assert.That(loaded, Is.Null, "truncated to " + length);
            }

            for (int length = 0; length < good.Length; length++)
            {
                Assert.That(MissionSaveFormat.TryDeserialize(Take(good, length), out _, out _), Is.False,
                    "truncated to " + length + " bytes");
            }

            Mission mission = NewMission();
            File.WriteAllBytes(LivePath, Take(good, good.Length / 2));
            mission.Autosave.Begin();
            Assert.That(mission.Autosave.ResumedFromSave, Is.False);
            AssertFresh(mission);
        }

        [Test]
        public void CorruptedLiveFile_Empty_LoadsAsFresh()
        {
            File.WriteAllBytes(LivePath, new byte[0]);

            Assert.That(MissionSaveStore.TryLoad(out MissionSaveRecord loaded), Is.False);
            Assert.That(loaded, Is.Null);

            Mission mission = NewMission();
            mission.Autosave.Begin();
            Assert.That(mission.Autosave.ResumedFromSave, Is.False);
            AssertFresh(mission);
        }

        [Test]
        public void LiveFile_WithOtherVersionOrExtraBytes_LoadsAsFresh()
        {
            byte[] good = MissionSaveFormat.Serialize(SampleRecord());

            // A future version with a correct length and checksum is still not trusted.
            byte[] otherVersion = (byte[])good.Clone();
            otherVersion[0] = 2;
            WriteCrc(otherVersion);
            File.WriteAllBytes(LivePath, otherVersion);
            Assert.That(MissionSaveStore.TryLoad(out _), Is.False, "version 2");

            byte[] longer = new byte[good.Length + 1];
            good.CopyTo(longer, 0);
            File.WriteAllBytes(LivePath, longer);
            Assert.That(MissionSaveStore.TryLoad(out _), Is.False, "one extra byte");

            Assert.That(MissionSaveFormat.TryDeserialize(null, out _, out _), Is.False, "null");
        }

        [Test]
        public void MissingSave_LoadsAsFresh_AndALeftoverTempAloneIsRemoved()
        {
            File.WriteAllBytes(TempPath, MissionSaveFormat.Serialize(SampleRecord())); // complete, but never moved

            Assert.That(MissionSaveStore.TryLoad(out MissionSaveRecord loaded), Is.False, "only the live file is read");
            Assert.That(loaded, Is.Null);
            Assert.That(File.Exists(TempPath), Is.False);
            Assert.That(File.Exists(LivePath), Is.False);
        }

        // ---- autosave moments ----

        [Test]
        public void Autosave_LootPickedUp_WritesExactlyOneSave()
        {
            Mission mission = StartedMission();

            Assert.That(mission.Machine.PickUpLoot("LOOT-01"), Is.True);
            mission.Autosave.Tick(Frame);

            Assert.That(mission.Autosave.SaveCount, Is.EqualTo(1));
            Assert.That(LoadLive().LootPickedUp, Is.EqualTo(new[] { "LOOT-01" }));

            Assert.That(mission.Machine.PickUpLoot("LOOT-01"), Is.False, "already picked up");
            Assert.That(mission.Machine.PickUpLoot("LOOT-99"), Is.False, "unknown id");
            mission.Autosave.Tick(Frame);
            mission.Autosave.Tick(Frame);
            Assert.That(mission.Autosave.SaveCount, Is.EqualTo(1), "no save when PickUpLoot returns false or nothing happens");
        }

        [Test]
        public void Autosave_ChestOpened_WritesExactlyOneSave()
        {
            Mission mission = StartedMission();

            Assert.That(mission.Machine.OpenChest("CHEST-02"), Is.True);
            mission.Autosave.Tick(Frame);

            Assert.That(mission.Autosave.SaveCount, Is.EqualTo(1));
            Assert.That(LoadLive().ChestsOpened, Is.EqualTo(new[] { "CHEST-02" }));

            Assert.That(mission.Machine.OpenChest("CHEST-02"), Is.False, "already open");
            mission.Autosave.Tick(Frame);
            Assert.That(mission.Autosave.SaveCount, Is.EqualTo(1), "no save when OpenChest returns false");
        }

        [Test]
        public void Autosave_EnemyDefeated_WritesExactlyOneSave()
        {
            Mission mission = StartedMission();

            Assert.That(mission.Machine.DefeatEnemy("ENEMY-03"), Is.True);
            mission.Autosave.Tick(Frame);

            Assert.That(mission.Autosave.SaveCount, Is.EqualTo(1));
            Assert.That(LoadLive().EnemiesDefeated, Is.EqualTo(new[] { "ENEMY-03" }));

            Assert.That(mission.Machine.DefeatEnemy("ENEMY-03"), Is.False, "already defeated");
            mission.Autosave.Tick(Frame);
            Assert.That(mission.Autosave.SaveCount, Is.EqualTo(1), "no save when DefeatEnemy returns false");
        }

        [Test]
        public void Autosave_CombatEnds_WritesExactlyOneSave()
        {
            Mission mission = StartedMission();

            mission.Machine.EngageEnemy("ENEMY-01");
            mission.Machine.TransitionTo(MissionPhase.Combat);
            mission.Autosave.Tick(Frame);
            Assert.That(mission.Autosave.SaveCount, Is.EqualTo(0), "entering combat is not an autosave moment");

            mission.Machine.TransitionTo(MissionPhase.Exploring);
            mission.Autosave.Tick(Frame);
            Assert.That(mission.Autosave.SaveCount, Is.EqualTo(1));
            Assert.That(LoadLive().MotionState, Is.EqualTo(MissionMotionState.Grounded));

            mission.Autosave.Tick(Frame);
            Assert.That(mission.Autosave.SaveCount, Is.EqualTo(1));
        }

        [Test]
        public void Autosave_Healed_WritesExactlyOneSave()
        {
            Mission mission = StartedMission();

            mission.Machine.Heal(5);
            mission.Autosave.Tick(Frame);
            Assert.That(mission.Autosave.SaveCount, Is.EqualTo(0), "a heal at full health changes nothing");

            mission.Machine.ApplyDamage(6);
            mission.Autosave.Tick(Frame);
            Assert.That(mission.Autosave.SaveCount, Is.EqualTo(0), "damage is not an autosave moment");

            mission.Machine.Heal(2);
            mission.Autosave.Tick(Frame);
            Assert.That(mission.Autosave.SaveCount, Is.EqualTo(1));
            Assert.That(LoadLive().Health, Is.EqualTo(MaxHealth - 6 + 2));
        }

        [Test]
        public void Autosave_PlayerDies_WritesExactlyOneSave_AndDeadComesBackDead()
        {
            Mission mission = StartedMission();

            mission.Machine.ApplyDamage(MaxHealth);
            Assert.That(mission.Machine.Phase, Is.EqualTo(MissionPhase.Dead));
            mission.Autosave.Tick(Frame);

            Assert.That(mission.Autosave.SaveCount, Is.EqualTo(1));
            MissionSaveRecord live = LoadLive();
            Assert.That(live.IsDead, Is.True);
            Assert.That(live.Health, Is.EqualTo(0));

            Mission relaunched = StartedMission();
            Assert.That(relaunched.Autosave.ResumedFromSave, Is.True);
            Assert.That(relaunched.Machine.Phase, Is.EqualTo(MissionPhase.Dead), "a failed mission does not come back alive");
        }

        [Test]
        public void Autosave_Every30Seconds_WhileGroundedAndExploring()
        {
            Mission mission = StartedMission();

            mission.Autosave.Tick(29.9f);
            Assert.That(mission.Autosave.SaveCount, Is.EqualTo(0), "29.9 s");

            mission.Autosave.Tick(0.2f);
            Assert.That(mission.Autosave.SaveCount, Is.EqualTo(1), "30.1 s");

            mission.Autosave.Tick(29.9f);
            Assert.That(mission.Autosave.SaveCount, Is.EqualTo(1), "29.9 s after the timer save");

            mission.Autosave.Tick(0.2f);
            Assert.That(mission.Autosave.SaveCount, Is.EqualTo(2), "30.1 s after the timer save");
        }

        [Test]
        public void AutosaveTimer_RestartsAfterAnySave()
        {
            Mission mission = StartedMission();

            mission.Autosave.Tick(20f);
            mission.Machine.PickUpLoot("LOOT-01");
            mission.Autosave.Tick(Frame);
            Assert.That(mission.Autosave.SaveCount, Is.EqualTo(1));

            mission.Autosave.Tick(20f);
            Assert.That(mission.Autosave.SaveCount, Is.EqualTo(1), "20 s after the loot save, 40 s after the start");
        }

        [Test]
        public void AutosaveTimer_DoesNotFire_WhileAirborne()
        {
            Mission mission = StartedMission();

            mission.Machine.SetGrounded(false);
            mission.Autosave.Tick(31f);
            mission.Autosave.Tick(31f);
            Assert.That(mission.Autosave.SaveCount, Is.EqualTo(0), "airborne");

            mission.Machine.SetGrounded(true);
            mission.Autosave.Tick(Frame);
            Assert.That(mission.Autosave.SaveCount, Is.EqualTo(1), "fires once back on the ground");
        }

        [Test]
        public void AutosaveTimer_DoesNotFire_WhileFalling()
        {
            Mission mission = StartedMission();

            StartFalling(mission);
            mission.Autosave.Tick(31f);
            mission.Autosave.Tick(31f);
            Assert.That(mission.Autosave.SaveCount, Is.EqualTo(0));
        }

        [Test]
        public void AutosaveTimer_DoesNotFire_InCombat()
        {
            Mission mission = StartedMission();

            mission.Machine.EngageEnemy("ENEMY-01");
            mission.Machine.TransitionTo(MissionPhase.Combat);
            mission.Autosave.Tick(31f);
            mission.Autosave.Tick(31f);
            Assert.That(mission.Autosave.SaveCount, Is.EqualTo(0));
        }

        [Test]
        public void HitInCombat_WritesNoSave()
        {
            Mission mission = StartedMission();

            mission.Machine.EngageEnemy("ENEMY-01");
            mission.Machine.TransitionTo(MissionPhase.Combat);
            mission.Machine.ApplyDamage(3);
            mission.Autosave.Tick(Frame);
            mission.Machine.ApplyDamage(2);
            mission.Autosave.Tick(Frame);

            Assert.That(mission.Autosave.SaveCount, Is.EqualTo(0));
            Assert.That(File.Exists(LivePath), Is.False);
        }

        [Test]
        public void SeveralTriggersInOneFrame_MakeOneWrite()
        {
            Mission mission = StartedMission();

            mission.Machine.ApplyDamage(5);
            mission.Machine.PickUpLoot("LOOT-01");
            mission.Machine.PickUpLoot("LOOT-02");
            mission.Machine.OpenChest("CHEST-01");
            mission.Machine.DefeatEnemy("ENEMY-01");
            mission.Machine.Heal(1);
            mission.Autosave.Tick(31f); // the timer is due in the same frame as well

            Assert.That(mission.Autosave.SaveCount, Is.EqualTo(1));
            MissionSaveRecord live = LoadLive();
            Assert.That(live.LootPickedUp, Is.EqualTo(new[] { "LOOT-01", "LOOT-02" }));
            Assert.That(live.ChestsOpened, Is.EqualTo(new[] { "CHEST-01" }));
            Assert.That(live.EnemiesDefeated, Is.EqualTo(new[] { "ENEMY-01" }));
            Assert.That(live.Health, Is.EqualTo(MaxHealth - 5 + 1));
        }

        [Test]
        public void Triggers_BeforeTheFrameEnds_WriteNothingYet()
        {
            Mission mission = StartedMission();

            mission.Machine.PickUpLoot("LOOT-01");

            Assert.That(mission.Autosave.SaveCount, Is.EqualTo(0), "the write happens in Tick, once per frame");
            Assert.That(File.Exists(LivePath), Is.False);
        }

        // ---- full round trip through a relaunch ----

        [Test]
        public void Relaunch_RestoresTheSaveList_AfterAwake_OnThePlayerTransform()
        {
            var zones = new FakeZones { Zone = "Mineshaft" };
            Mission mission = StartedMission(zones);
            mission.Machine.PickUpLoot("LOOT-02");
            mission.Machine.PickUpLoot("LOOT-01");
            mission.Machine.OpenChest("CHEST-03");
            mission.Machine.DefeatEnemy("ENEMY-05");
            mission.Machine.ApplyDamage(7);
            mission.Player.position = new Vector3(104.8f, 3f, 38.2f);
            mission.Machine.EngageEnemy("ENEMY-06");
            mission.Machine.TransitionTo(MissionPhase.Combat);
            RaiseSuspending(SuspendReason.IosPhoneCall);
            Assert.That(LoadLive().MotionState, Is.EqualTo(MissionMotionState.InCombat));

            Mission relaunched = NewMission(zones);
            Assert.That(relaunched.Player.position, Is.EqualTo(Spawn), "Awake put the player at spawn");
            relaunched.Autosave.Begin();

            Assert.That(relaunched.Autosave.ResumedFromSave, Is.True);
            MissionSaveRecord now = relaunched.Machine.CaptureSaveRecord("");
            Assert.That(now.LootPickedUp, Is.EqualTo(new[] { "LOOT-01", "LOOT-02" }));
            Assert.That(now.ChestsOpened, Is.EqualTo(new[] { "CHEST-03" }));
            Assert.That(now.EnemiesDefeated, Is.EqualTo(new[] { "ENEMY-05" }));
            Assert.That(now.Health, Is.EqualTo(MaxHealth - 7));
            Assert.That(relaunched.Machine.Score, Is.EqualTo(100), "Score is recomputed");
            AssertPosition(relaunched.Player.position, new Vector3(104.8f, 3f, 38.2f), "player transform");
            Assert.That(relaunched.Machine.Phase, Is.EqualTo(MissionPhase.Exploring), "combat is not restored");
            Assert.That(relaunched.Machine.MotionState, Is.EqualTo(MissionMotionState.Grounded));
            Assert.That(relaunched.Autosave.SaveCount, Is.EqualTo(0), "loading writes nothing");
        }

        // ---- suspend ----

        [TestCase("Pit A", 58f, 10f, 22f)]
        [TestCase("Pit B", 132f, 4f, 62f)]
        public void Suspend_MidFall_Saves_AndTheLoadResolvesToThePitSafePoint(string pit, float x, float y, float z)
        {
            var zones = new FakeZones { Zone = pit };
            Mission mission = StartedMission(zones);
            mission.Machine.ApplyDamage(6);
            mission.Machine.PickUpLoot("LOOT-01");
            mission.Autosave.Tick(Frame);
            Assert.That(mission.Autosave.SaveCount, Is.EqualTo(1));

            var midAir = new Vector3(x + 8.75f, y - 16.4f, z + 1.1f);
            mission.Player.position = midAir;
            StartFalling(mission);
            RaiseSuspending(SuspendReason.SwitchSleepSuspend);

            Assert.That(mission.Autosave.SaveCount, Is.EqualTo(2), "the suspend wrote a save mid-fall");
            Assert.That(File.Exists(TempPath), Is.False, "write, move and commit all finished inside the handler");
            MissionSaveRecord live = LoadLive();
            Assert.That(live.MotionState, Is.EqualTo(MissionMotionState.Falling));
            Assert.That(live.MissionZone, Is.EqualTo(pit));
            AssertPosition(live.Position, midAir, "the save holds the raw position");

            Mission relaunched = StartedMission(zones);
            Assert.That(relaunched.Autosave.ResumedFromSave, Is.True);
            AssertPosition(relaunched.Player.position, new Vector3(x, y, z), "resume position");
            MissionSaveRecord now = relaunched.Machine.CaptureSaveRecord(pit);
            Assert.That(now.Health, Is.EqualTo(MaxHealth - 6), "health unchanged; the player does not die");
            Assert.That(now.LootPickedUp, Is.EqualTo(new[] { "LOOT-01" }));
            Assert.That(relaunched.Machine.Phase, Is.EqualTo(MissionPhase.Exploring));
            Assert.That(now.MotionState, Is.EqualTo(MissionMotionState.Grounded), "not falling");
        }

        [Test]
        public void Suspend_MidFall_BeforeTheStateMachineHasEnteredFalling_StillCountsAsAPitFall()
        {
            var zones = new FakeZones { Zone = "Pit A" };
            Mission mission = StartedMission(zones);
            mission.Player.position = new Vector3(66.75f, 9.5f, 23.1f);
            mission.Machine.SetGrounded(false);
            mission.Machine.SetNearPit(true); // Update() has not run: Phase is still Exploring
            RaiseSuspending(SuspendReason.AndroidPhoneCall);

            Assert.That(LoadLive().MotionState, Is.EqualTo(MissionMotionState.Falling));
            Mission relaunched = StartedMission(zones);
            AssertPosition(relaunched.Player.position, MissionResume.PitASafePoint, "resume position");
        }

        [Test]
        public void Suspend_MidJump_OnTheRopeBridge_ResolvesToTheDeckHeight()
        {
            var zones = new FakeZones { Zone = "Rope Bridge" };
            Mission mission = StartedMission(zones);
            mission.Player.position = new Vector3(8.35f, 19.35f, 14.2f);
            mission.Machine.SetGrounded(false);
            RaiseSuspending(SuspendReason.SwitchSleepSuspend);

            Assert.That(LoadLive().MotionState, Is.EqualTo(MissionMotionState.Jumping));
            Mission relaunched = StartedMission(zones);
            AssertPosition(relaunched.Player.position, new Vector3(8.35f, 18f, 14.2f), "resume position");
        }

        [Test]
        public void MidAirSave_ThatCannotBePlaced_ResumesAtSpawn_NeverMidAir()
        {
            // No zone provider: the save cannot say which pit, and no ground height is known.
            Mission mission = StartedMission();
            mission.Machine.PickUpLoot("LOOT-01");
            mission.Player.position = new Vector3(66.75f, -6.4f, 23.1f);
            StartFalling(mission);
            RaiseSuspending(SuspendReason.OtherSuddenShutdown);
            mission.Autosave.End();

            Mission relaunched = StartedMission();
            AssertPosition(relaunched.Player.position, Spawn, "falling, unknown pit");
            Assert.That(relaunched.Machine.CaptureSaveRecord("").LootPickedUp, Is.EqualTo(new[] { "LOOT-01" }));

            relaunched.Player.position = new Vector3(100f, 9f, 30f);
            relaunched.Machine.SetGrounded(false);
            RaiseSuspending(SuspendReason.OtherSuddenShutdown);
            relaunched.Autosave.End();

            Mission third = StartedMission();
            AssertPosition(third.Player.position, Spawn, "jumping, unknown ground height");
        }

        [Test]
        public void Suspend_SavesOnEveryReason_InEveryMotionState()
        {
            var zones = new FakeZones { Zone = "Pit B" };
            var reasons = (SuspendReason[])Enum.GetValues(typeof(SuspendReason));
            Assert.That(reasons.Length, Is.EqualTo(4));

            foreach (SuspendReason reason in reasons)
            {
                foreach (MissionMotionState motion in new[]
                {
                    MissionMotionState.Grounded, MissionMotionState.InCombat,
                    MissionMotionState.Jumping, MissionMotionState.Falling,
                })
                {
                    Mission mission = StartedMission(zones);
                    int before = mission.Autosave.SaveCount;
                    var position = new Vector3(130f + (int)reason, 4f, 60f + (int)motion);
                    mission.Player.position = position;

                    switch (motion)
                    {
                        case MissionMotionState.InCombat:
                            mission.Machine.EngageEnemy("ENEMY-10");
                            mission.Machine.TransitionTo(MissionPhase.Combat);
                            break;
                        case MissionMotionState.Jumping:
                            mission.Machine.SetGrounded(false);
                            break;
                        case MissionMotionState.Falling:
                            StartFalling(mission);
                            break;
                    }

                    RaiseSuspending(reason);

                    string label = reason + " / " + motion;
                    Assert.That(mission.Autosave.SaveCount, Is.EqualTo(before + 1), label);
                    MissionSaveRecord live = LoadLive();
                    Assert.That(live.MotionState, Is.EqualTo(motion), label);
                    AssertPosition(live.Position, position, label);
                    Assert.That(mission.Autosave.LastSuspendSaveSeconds, Is.LessThan(SuspendBudgetSeconds), label);

                    mission.Autosave.End();
                }
            }
        }

        [Test]
        public void Suspend_WritesNothing_BeforeTheMissionHasStarted()
        {
            Assert.That(MissionSaveStore.TrySave(SampleRecord()), Is.True);
            byte[] good = File.ReadAllBytes(LivePath);

            Mission mission = NewMission(); // Awake has run, Begin has not: memory holds defaults
            RaiseSuspending(SuspendReason.IosPhoneCall);

            Assert.That(mission.Autosave.HasStarted, Is.False);
            Assert.That(File.ReadAllBytes(LivePath), Is.EqualTo(good), "the good save is not overwritten with defaults");
        }

        [Test]
        public void Suspend_WritesNothing_WhenNothingChangedSinceTheLastSave()
        {
            Mission mission = StartedMission();

            RaiseSuspending(SuspendReason.IosPhoneCall);
            Assert.That(mission.Autosave.SaveCount, Is.EqualTo(0), "fresh mission, nothing happened");
            Assert.That(File.Exists(LivePath), Is.False);

            mission.Player.position = new Vector3(14f, 64f, -8f);
            RaiseSuspending(SuspendReason.IosPhoneCall);
            Assert.That(mission.Autosave.SaveCount, Is.EqualTo(1), "the player moved");

            RaiseSuspending(SuspendReason.IosPhoneCall);
            RaiseSuspending(SuspendReason.SwitchSleepSuspend);
            Assert.That(mission.Autosave.SaveCount, Is.EqualTo(1), "nothing changed since that save");

            Mission relaunched = StartedMission();
            RaiseSuspending(SuspendReason.IosPhoneCall);
            Assert.That(relaunched.Autosave.SaveCount, Is.EqualTo(0), "just loaded, nothing changed");
        }

        [Test]
        public void Suspend_ClearsThePendingAutosave_SoTheFrameStillMakesOneWrite()
        {
            Mission mission = StartedMission();

            mission.Machine.PickUpLoot("LOOT-01");
            RaiseSuspending(SuspendReason.AndroidPhoneCall);
            mission.Autosave.Tick(Frame);

            Assert.That(mission.Autosave.SaveCount, Is.EqualTo(1));
        }

        [Test]
        public void End_UnsubscribesFromOnSuspending_AndFromTheStateMachine()
        {
            Mission mission = StartedMission();
            mission.Autosave.End();

            mission.Player.position = new Vector3(20f, 64f, -8f);
            mission.Machine.PickUpLoot("LOOT-01");
            RaiseSuspending(SuspendReason.OtherSuddenShutdown);
            mission.Autosave.Tick(Frame);

            Assert.That(mission.Autosave.SaveCount, Is.EqualTo(0));
            Assert.That(File.Exists(LivePath), Is.False);
            Assert.That(SuspendSubscriberCount(), Is.EqualTo(0), "no handler left on SavePlatform.OnSuspending");
        }

        [Test]
        public void SuspendSave_FailedWrite_KeepsTheLastGoodSave_AndDoesNotThrow()
        {
            Mission mission = StartedMission();
            mission.Machine.PickUpLoot("LOOT-01");
            mission.Autosave.Tick(Frame);
            byte[] good = File.ReadAllBytes(LivePath);

            mission.Machine.ApplyDamage(4);
            SavePlatform.SimulatedCutOffAfterBytes = 10;
            LogAssert.Expect(LogType.Error, new Regex("Save failed at WriteBytes"));
            Assert.DoesNotThrow(() => RaiseSuspending(SuspendReason.SwitchSleepSuspend));

            Assert.That(mission.Autosave.SaveCount, Is.EqualTo(1));
            Assert.That(File.ReadAllBytes(LivePath), Is.EqualTo(good));

            RaiseSuspending(SuspendReason.SwitchSleepSuspend); // still unsaved, so this one writes
            Assert.That(mission.Autosave.SaveCount, Is.EqualTo(2));
            Assert.That(LoadLive().Health, Is.EqualTo(MaxHealth - 4));
        }

        [Test]
        public void SuspendSave_FinishesWellInsideTheTightestBudget()
        {
            // Worst case for size: everything collected, the longest zone name.
            var zones = new FakeZones { Zone = "Spawn Meadow" };
            Mission mission = StartedMission(zones);
            foreach (string id in MissionStateMachine.LootIds) mission.Machine.PickUpLoot(id);
            foreach (string id in MissionStateMachine.ChestIds) mission.Machine.OpenChest(id);
            for (int i = 0; i < MissionStateMachine.EnemyIds.Length - 1; i++) mission.Machine.DefeatEnemy(MissionStateMachine.EnemyIds[i]);
            mission.Machine.ApplyDamage(13);
            StartFalling(mission);

            const int runs = 25;
            var seconds = new List<double>();
            for (int i = 0; i < runs; i++)
            {
                mission.Player.position = new Vector3(138.15f + i, -11.2f, 64.85f); // something changed
                Stopwatch stopwatch = Stopwatch.StartNew();
                RaiseSuspending(SuspendReason.IosPhoneCall);
                stopwatch.Stop();
                seconds.Add(stopwatch.Elapsed.TotalSeconds);
            }

            Assert.That(mission.Autosave.SaveCount, Is.EqualTo(runs), "every suspend wrote");
            long sizeBytes = new FileInfo(LivePath).Length;
            double first = seconds[0];
            seconds.Sort();
            double median = seconds[runs / 2];
            double worst = seconds[runs - 1];

            string report = "MISSION-SAVE-MEASUREMENT fullSaveSizeBytes=" + sizeBytes
                + " suspendSaveSeconds first=" + first.ToString("0.000000")
                + " median=" + median.ToString("0.000000")
                + " worst=" + worst.ToString("0.000000")
                + " runs=" + runs + " budget=" + SuspendBudgetSeconds;
            Debug.Log(report);
            TestContext.WriteLine(report);

            Assert.That(worst, Is.LessThan(WellInsideBudgetSeconds),
                "slowest of " + runs + " suspend saves, including the first (cold) one; budget is " + SuspendBudgetSeconds + " s");
        }

        [Test]
        public void FreshSaveSize_IsReported()
        {
            int smallest = MissionSaveFormat.Serialize(new MissionSaveRecord()).Length;
            string report = "MISSION-SAVE-MEASUREMENT emptySaveSizeBytes=" + smallest;
            Debug.Log(report);
            TestContext.WriteLine(report);
            Assert.That(smallest, Is.GreaterThanOrEqualTo(12));
        }

        // ---- resume rules shared with the RC cases ----

        [Test]
        public void SaveAndQuitMoment_ResolveWithTheSameRules()
        {
            var quit = new QuitMoment
            {
                Id = "T-01",
                MotionState = "Falling",
                Position = new Vector3(138.15f, -11.2f, 64.85f),
                Health = 4,
                LootPickedUp = new[] { "LOOT-01" },
                ChestsOpened = new string[0],
                EnemiesDefeated = new[] { "ENEMY-01" },
                MissionZone = "Pit B",
            };
            var save = new MissionSaveRecord
            {
                MotionState = MissionMotionState.Falling,
                Position = quit.Position,
                Health = 4,
                LootPickedUp = new[] { "LOOT-01" },
                EnemiesDefeated = new[] { "ENEMY-01" },
                MissionZone = "Pit B",
            };

            ResumeState fromQuit = MissionResume.Resolve(quit);
            ResumeState fromSave = MissionResume.Resolve(save, MissionResume.DefaultGroundHeights, Spawn, out string warning);

            Assert.That(warning, Is.Null);
            AssertPosition(fromSave.Position, fromQuit.Position, "position");
            Assert.That(fromSave.Health, Is.EqualTo(fromQuit.Health));
            Assert.That(fromSave.Phase, Is.EqualTo(fromQuit.Phase));
            Assert.That(fromSave.IsAlive, Is.EqualTo(fromQuit.IsAlive));
            Assert.That(fromSave.LootPickedUp, Is.EqualTo(fromQuit.LootPickedUp));
            Assert.That(fromSave.EnemiesDefeated, Is.EqualTo(fromQuit.EnemiesDefeated));
            Assert.That(quit.Position, Is.EqualTo(new Vector3(138.15f, -11.2f, 64.85f)), "Resolve does not modify its input");
        }

        // ---- fixture helpers ----

        private sealed class Mission
        {
            public MissionStateMachine Machine;
            public MissionAutosave Autosave;
            public Transform Player;
        }

        private sealed class FakeZones : IMissionZoneProvider
        {
            public string Zone = "";

            public string ZoneAt(Vector3 position)
            {
                return Zone;
            }
        }

        private string LivePath => Path.Combine(saveDirectory, SavePlatform.LiveSaveFileName);

        private string TempPath => Path.Combine(saveDirectory, SavePlatform.TempSaveFileName);

        /// <summary>A mission as the scene would have it just after Awake(): nothing loaded yet.</summary>
        private Mission NewMission(IMissionZoneProvider zones = null)
        {
            var player = new GameObject("Player (test)");
            var host = new GameObject("MissionStateMachine (test)");
            created.Add(player);
            created.Add(host);

            var machine = host.AddComponent<MissionStateMachine>();
            var serialized = new SerializedObject(machine);
            serialized.FindProperty("playerTransform").objectReferenceValue = player.transform;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            MethodInfo awake = typeof(MissionStateMachine).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(awake, Is.Not.Null, "MissionStateMachine.Awake");
            awake.Invoke(machine, null);

            var autosave = host.AddComponent<MissionAutosave>();
            autosave.ZoneProvider = zones;
            autosaves.Add(autosave);

            return new Mission { Machine = machine, Autosave = autosave, Player = player.transform };
        }

        /// <summary>A mission after Start(): the save, if any, has been loaded and applied.</summary>
        private Mission StartedMission(IMissionZoneProvider zones = null)
        {
            Mission mission = NewMission(zones);
            mission.Autosave.Begin();
            Assert.That(mission.Autosave.HasStarted, Is.True);
            return mission;
        }

        private static void StartFalling(Mission mission)
        {
            mission.Machine.SetGrounded(false);
            mission.Machine.SetNearPit(true);
            mission.Machine.TransitionTo(MissionPhase.Falling);
            Assert.That(mission.Machine.Phase, Is.EqualTo(MissionPhase.Falling));
        }

        private static void RaiseSuspending(SuspendReason reason)
        {
            MethodInfo raise = typeof(SavePlatform).GetMethod("RaiseSuspending", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(raise, Is.Not.Null, "SavePlatform.RaiseSuspending");
            raise.Invoke(null, new object[] { reason });
        }

        private static int SuspendSubscriberCount()
        {
            FieldInfo field = typeof(SavePlatform).GetField("OnSuspending", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, "backing field of SavePlatform.OnSuspending");
            var handlers = (Delegate)field.GetValue(null);
            return handlers == null ? 0 : handlers.GetInvocationList().Length;
        }

        /// <summary>Reads the live file straight from disk, without the load path's side effects.</summary>
        private MissionSaveRecord LoadLive()
        {
            Assert.That(File.Exists(LivePath), Is.True, "live save file exists");
            Assert.That(
                MissionSaveFormat.TryDeserialize(File.ReadAllBytes(LivePath), out MissionSaveRecord record, out string problem),
                Is.True, "live save is valid: " + problem);
            return record;
        }

        private static MissionSaveRecord SampleRecord()
        {
            return new MissionSaveRecord
            {
                LootPickedUp = new[] { "LOOT-01", "LOOT-02", "LOOT-03" },
                ChestsOpened = new[] { "CHEST-01" },
                EnemiesDefeated = new[] { "ENEMY-01", "ENEMY-02" },
                Health = 14,
                Position = new Vector3(66.75f, -6.4f, 23.1f),
                MotionState = MissionMotionState.Falling,
                MissionZone = "Pit A",
                IsDead = false,
            };
        }

        private static int CutOffBytes(string cutOffPoint, int fullLength)
        {
            switch (cutOffPoint)
            {
                case "zero bytes": return 0;
                case "half": return fullLength / 2;
                case "one byte short": return fullLength - 1;
                default: throw new ArgumentException(cutOffPoint);
            }
        }

        private static byte[] Flip(byte[] bytes, int index)
        {
            byte[] copy = (byte[])bytes.Clone();
            copy[index] ^= 0xFF;
            return copy;
        }

        private static byte[] Take(byte[] bytes, int length)
        {
            var copy = new byte[length];
            Array.Copy(bytes, copy, length);
            return copy;
        }

        private static void WriteCrc(byte[] bytes)
        {
            uint crc = MissionSaveFormat.Crc32(bytes, 0, bytes.Length - 4);
            BitConverter.GetBytes(crc).CopyTo(bytes, bytes.Length - 4);
        }

        private static void AssertSameRecord(MissionSaveRecord expected, MissionSaveRecord actual)
        {
            Assert.That(actual, Is.Not.Null, "record");
            Assert.That(actual.LootPickedUp, Is.EqualTo(expected.LootPickedUp), "loot picked up");
            Assert.That(actual.ChestsOpened, Is.EqualTo(expected.ChestsOpened), "chests opened");
            Assert.That(actual.EnemiesDefeated, Is.EqualTo(expected.EnemiesDefeated), "enemies defeated");
            Assert.That(actual.Health, Is.EqualTo(expected.Health), "health");
            Assert.That(actual.Position.x, Is.EqualTo(expected.Position.x), "position x (exact)");
            Assert.That(actual.Position.y, Is.EqualTo(expected.Position.y), "position y (exact)");
            Assert.That(actual.Position.z, Is.EqualTo(expected.Position.z), "position z (exact)");
            Assert.That(actual.MotionState, Is.EqualTo(expected.MotionState), "motion state");
            Assert.That(actual.MissionZone, Is.EqualTo(expected.MissionZone), "mission zone");
            Assert.That(actual.IsDead, Is.EqualTo(expected.IsDead), "dead");
        }

        private static void AssertFresh(Mission mission)
        {
            MissionSaveRecord now = mission.Machine.CaptureSaveRecord("");
            Assert.That(now.LootPickedUp, Is.Empty, "fresh: loot");
            Assert.That(now.ChestsOpened, Is.Empty, "fresh: chests");
            Assert.That(now.EnemiesDefeated, Is.Empty, "fresh: enemies");
            Assert.That(now.Health, Is.EqualTo(MaxHealth), "fresh: health");
            Assert.That(mission.Machine.Phase, Is.EqualTo(MissionPhase.Exploring), "fresh: phase");
            AssertPosition(mission.Player.position, Spawn, "fresh: position");
        }

        private static void AssertPosition(Vector3 actual, Vector3 expected, string label)
        {
            Assert.That(actual.x, Is.EqualTo(expected.x).Within(0.001f), label + " x");
            Assert.That(actual.y, Is.EqualTo(expected.y).Within(0.001f), label + " y");
            Assert.That(actual.z, Is.EqualTo(expected.z).Within(0.001f), label + " z");
        }
    }
}
