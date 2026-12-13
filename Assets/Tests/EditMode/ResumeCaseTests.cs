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
    /// "Mission Slice Quit Moments Capture.xlsx", copied here in full) and the exact state that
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
            // RC-01: Standing at spawn just after the mission intro
            // Position rule: recorded (Motion State "Grounded").
            // OPEN QUESTION: SRP-01 applies when the recorded position "sits inside the intro cutscene volume". The workbook
            // gives no bounds for that volume. The row is at spawn, 15 s in, "just after the mission intro", about 2 units
            // from SRP-01. If it is inside, the expected position becomes SRP-01 "Spawn campfire" (-50, 12, 5).
            // Until that is answered the expected position follows the rule above.
            yield return new TestCaseData(
                new QuitMoment
                {
                    Id = "RC-01",
                    InterruptionType = "other_sudden_shutdown",
                    Platform = "Windows",
                    MissionBeat = "Standing at spawn just after the mission intro",
                    TimeIntoMissionSeconds = 15,
                    MotionState = "Grounded",
                    Position = new Vector3(-52f, 12f, 4.5f),
                    Health = 20,
                    LootPickedUp = new string[0],
                    ChestsOpened = new string[0],
                    EnemiesDefeated = new string[0],
                    MissionZone = "Spawn Meadow",
                    CapturedOn = "2026-10-06",
                },
                new ResumeState
                {
                    LootPickedUp = new string[0],
                    ChestsOpened = new string[0],
                    EnemiesDefeated = new string[0],
                    Health = 20,
                    Position = new Vector3(-52f, 12f, 4.5f),
                    IsAlive = true,
                    Phase = MissionPhase.Exploring,
                    EngagedEnemies = new string[0],
                    IsFalling = false,
                })
                .SetName("RC-01")
                .SetCategory(OpenQuestion);

            // RC-02: Picking up the iron sword by the spawn campfire
            // Position rule: recorded (Motion State "Grounded").
            // OPEN QUESTION: same missing intro cutscene volume bounds as RC-01. The beat is "by the spawn campfire" and
            // SRP-01 is the "Spawn campfire" point. If the position is inside the volume, the expected position becomes
            // SRP-01 "Spawn campfire" (-50, 12, 5).
            // Until that is answered the expected position follows the rule above.
            yield return new TestCaseData(
                new QuitMoment
                {
                    Id = "RC-02",
                    InterruptionType = "switch_sleep_suspend",
                    Platform = "Nintendo Switch",
                    MissionBeat = "Picking up the iron sword by the spawn campfire",
                    TimeIntoMissionSeconds = 48,
                    MotionState = "Grounded",
                    Position = new Vector3(-44.25f, 12f, 6.1f),
                    Health = 20,
                    LootPickedUp = new[] { "LOOT-01" },
                    ChestsOpened = new string[0],
                    EnemiesDefeated = new string[0],
                    MissionZone = "Spawn Meadow",
                    CapturedOn = "2026-10-07",
                },
                new ResumeState
                {
                    LootPickedUp = new[] { "LOOT-01" },
                    ChestsOpened = new string[0],
                    EnemiesDefeated = new string[0],
                    Health = 20,
                    Position = new Vector3(-44.25f, 12f, 6.1f),
                    IsAlive = true,
                    Phase = MissionPhase.Exploring,
                    EngagedEnemies = new string[0],
                    IsFalling = false,
                })
                .SetName("RC-02")
                .SetCategory(OpenQuestion);

            // RC-03: Fighting the second zombie at the meadow fence
            // Position rule: recorded (Motion State "In Combat").
            yield return new TestCaseData(
                new QuitMoment
                {
                    Id = "RC-03",
                    InterruptionType = "ios_phone_call",
                    Platform = "iOS",
                    MissionBeat = "Fighting the second zombie at the meadow fence",
                    TimeIntoMissionSeconds = 96,
                    MotionState = "In Combat",
                    Position = new Vector3(-33.8f, 12f, 9.4f),
                    Health = 15,
                    LootPickedUp = new[] { "LOOT-01" },
                    ChestsOpened = new string[0],
                    EnemiesDefeated = new[] { "ENEMY-01" },
                    MissionZone = "Spawn Meadow",
                    CapturedOn = "2026-10-09",
                },
                new ResumeState
                {
                    LootPickedUp = new[] { "LOOT-01" },
                    ChestsOpened = new string[0],
                    EnemiesDefeated = new[] { "ENEMY-01" },
                    Health = 15,
                    Position = new Vector3(-33.8f, 12f, 9.4f),
                    IsAlive = true,
                    Phase = MissionPhase.Exploring,
                    EngagedEnemies = new string[0],
                    IsFalling = false,
                })
                .SetName("RC-03");

            // RC-04: Opening the meadow supply chest by the windmill
            // Position rule: recorded (Motion State "Opening Chest").
            yield return new TestCaseData(
                new QuitMoment
                {
                    Id = "RC-04",
                    InterruptionType = "android_phone_call",
                    Platform = "Android",
                    MissionBeat = "Opening the meadow supply chest by the windmill",
                    TimeIntoMissionSeconds = 142,
                    MotionState = "Opening Chest",
                    Position = new Vector3(-24.6f, 12f, 11.2f),
                    Health = 15,
                    LootPickedUp = new[] { "LOOT-01" },
                    ChestsOpened = new[] { "CHEST-01" },
                    EnemiesDefeated = new[] { "ENEMY-01", "ENEMY-02" },
                    MissionZone = "Spawn Meadow",
                    CapturedOn = "2026-10-12",
                },
                new ResumeState
                {
                    LootPickedUp = new[] { "LOOT-01" },
                    ChestsOpened = new[] { "CHEST-01" },
                    EnemiesDefeated = new[] { "ENEMY-01", "ENEMY-02" },
                    Health = 15,
                    Position = new Vector3(-24.6f, 12f, 11.2f),
                    IsAlive = true,
                    Phase = MissionPhase.Exploring,
                    EngagedEnemies = new string[0],
                    IsFalling = false,
                })
                .SetName("RC-04");

            // RC-05: Stepping onto the rope bridge after the meadow chest
            // Position rule: recorded (Motion State "Grounded").
            // OPEN QUESTION: SRP-02 applies when the player quit on the rope bridge deck "and the deck planks have not
            // finished loading at resume". That is a fact about the relaunch, and no column of the capture records it,
            // so the row cannot prove it either way. If it holds, the expected position becomes
            // SRP-02 "Rope bridge near anchor" (-14, 18, 12).
            // Until that is answered the expected position follows the rule above.
            yield return new TestCaseData(
                new QuitMoment
                {
                    Id = "RC-05",
                    InterruptionType = "switch_sleep_suspend",
                    Platform = "Nintendo Switch",
                    MissionBeat = "Stepping onto the rope bridge after the meadow chest",
                    TimeIntoMissionSeconds = 205,
                    MotionState = "Grounded",
                    Position = new Vector3(-16.4f, 18f, 12.75f),
                    Health = 17,
                    LootPickedUp = new[] { "LOOT-01", "LOOT-02" },
                    ChestsOpened = new[] { "CHEST-01" },
                    EnemiesDefeated = new[] { "ENEMY-01", "ENEMY-02" },
                    MissionZone = "Rope Bridge",
                    CapturedOn = "2026-10-13",
                },
                new ResumeState
                {
                    LootPickedUp = new[] { "LOOT-01", "LOOT-02" },
                    ChestsOpened = new[] { "CHEST-01" },
                    EnemiesDefeated = new[] { "ENEMY-01", "ENEMY-02" },
                    Health = 17,
                    Position = new Vector3(-16.4f, 18f, 12.75f),
                    IsAlive = true,
                    Phase = MissionPhase.Exploring,
                    EngagedEnemies = new string[0],
                    IsFalling = false,
                })
                .SetName("RC-05")
                .SetCategory(OpenQuestion);

            // RC-06: Jumping over the rope knot on the bridge deck
            // Position rule: deck height. Jumping, not a pit case: recorded X and Z, Y = 18 (the deck height in RC-05,
            // RC-07 and RC-08) instead of the recorded mid-jump Y 19.35.
            // OPEN QUESTION: SRP-02 applies when the player quit on the rope bridge deck "and the deck planks have not
            // finished loading at resume". That is a fact about the relaunch, and no column of the capture records it,
            // so the row cannot prove it either way. If it holds, the expected position becomes
            // SRP-02 "Rope bridge near anchor" (-14, 18, 12).
            // Until that is answered the expected position follows the rule above.
            yield return new TestCaseData(
                new QuitMoment
                {
                    Id = "RC-06",
                    InterruptionType = "switch_sleep_suspend",
                    Platform = "Nintendo Switch",
                    MissionBeat = "Jumping over the rope knot on the bridge deck",
                    TimeIntoMissionSeconds = 268,
                    MotionState = "Jumping",
                    Position = new Vector3(8.35f, 19.35f, 14.2f),
                    Health = 17,
                    LootPickedUp = new[] { "LOOT-01", "LOOT-02", "LOOT-03" },
                    ChestsOpened = new[] { "CHEST-01" },
                    EnemiesDefeated = new[] { "ENEMY-01", "ENEMY-02" },
                    MissionZone = "Rope Bridge",
                    CapturedOn = "2026-10-14",
                },
                new ResumeState
                {
                    LootPickedUp = new[] { "LOOT-01", "LOOT-02", "LOOT-03" },
                    ChestsOpened = new[] { "CHEST-01" },
                    EnemiesDefeated = new[] { "ENEMY-01", "ENEMY-02" },
                    Health = 17,
                    Position = new Vector3(8.35f, 18f, 14.2f),
                    IsAlive = true,
                    Phase = MissionPhase.Exploring,
                    EngagedEnemies = new string[0],
                    IsFalling = false,
                })
                .SetName("RC-06")
                .SetCategory(OpenQuestion);

            // RC-07: Fighting the skeleton archer below the far bridge tower
            // Position rule: recorded (Motion State "In Combat").
            // OPEN QUESTION: SRP-02 applies when the player quit on the rope bridge deck "and the deck planks have not
            // finished loading at resume". That is a fact about the relaunch, and no column of the capture records it,
            // so the row cannot prove it either way. If it holds, the expected position becomes
            // SRP-02 "Rope bridge near anchor" (-14, 18, 12).
            // Also unproven for this row: whether it is on the deck at all. The beat says "below the far bridge tower",
            // but Y is the deck height 18 and X lies between RC-06 and RC-08.
            // Until that is answered the expected position follows the rule above.
            yield return new TestCaseData(
                new QuitMoment
                {
                    Id = "RC-07",
                    InterruptionType = "android_phone_call",
                    Platform = "Android",
                    MissionBeat = "Fighting the skeleton archer below the far bridge tower",
                    TimeIntoMissionSeconds = 331,
                    MotionState = "In Combat",
                    Position = new Vector3(31.1f, 18f, 16.8f),
                    Health = 11,
                    LootPickedUp = new[] { "LOOT-01", "LOOT-02", "LOOT-03" },
                    ChestsOpened = new[] { "CHEST-01" },
                    EnemiesDefeated = new[] { "ENEMY-01", "ENEMY-02", "ENEMY-03" },
                    MissionZone = "Rope Bridge",
                    CapturedOn = "2026-10-16",
                },
                new ResumeState
                {
                    LootPickedUp = new[] { "LOOT-01", "LOOT-02", "LOOT-03" },
                    ChestsOpened = new[] { "CHEST-01" },
                    EnemiesDefeated = new[] { "ENEMY-01", "ENEMY-02", "ENEMY-03" },
                    Health = 11,
                    Position = new Vector3(31.1f, 18f, 16.8f),
                    IsAlive = true,
                    Phase = MissionPhase.Exploring,
                    EngagedEnemies = new string[0],
                    IsFalling = false,
                })
                .SetName("RC-07")
                .SetCategory(OpenQuestion);

            // RC-08: Standing at the far end of the rope bridge after the tower chest
            // Position rule: recorded (Motion State "Grounded").
            // OPEN QUESTION: SRP-02 applies when the player quit on the rope bridge deck "and the deck planks have not
            // finished loading at resume". That is a fact about the relaunch, and no column of the capture records it,
            // so the row cannot prove it either way. If it holds, the expected position becomes
            // SRP-02 "Rope bridge near anchor" (-14, 18, 12).
            // Until that is answered the expected position follows the rule above.
            yield return new TestCaseData(
                new QuitMoment
                {
                    Id = "RC-08",
                    InterruptionType = "switch_sleep_suspend",
                    Platform = "Nintendo Switch",
                    MissionBeat = "Standing at the far end of the rope bridge after the tower chest",
                    TimeIntoMissionSeconds = 412,
                    MotionState = "Grounded",
                    Position = new Vector3(46.5f, 18f, 19.3f),
                    Health = 14,
                    LootPickedUp = new[] { "LOOT-01", "LOOT-02", "LOOT-03", "LOOT-04" },
                    ChestsOpened = new[] { "CHEST-01", "CHEST-02" },
                    EnemiesDefeated = new[] { "ENEMY-01", "ENEMY-02", "ENEMY-03", "ENEMY-04" },
                    MissionZone = "Rope Bridge",
                    CapturedOn = "2026-10-19",
                },
                new ResumeState
                {
                    LootPickedUp = new[] { "LOOT-01", "LOOT-02", "LOOT-03", "LOOT-04" },
                    ChestsOpened = new[] { "CHEST-01", "CHEST-02" },
                    EnemiesDefeated = new[] { "ENEMY-01", "ENEMY-02", "ENEMY-03", "ENEMY-04" },
                    Health = 14,
                    Position = new Vector3(46.5f, 18f, 19.3f),
                    IsAlive = true,
                    Phase = MissionPhase.Exploring,
                    EngagedEnemies = new string[0],
                    IsFalling = false,
                })
                .SetName("RC-08")
                .SetCategory(OpenQuestion);

            // RC-09: Walking down the ledge path toward Pit A
            // Position rule: recorded (Motion State "Grounded").
            yield return new TestCaseData(
                new QuitMoment
                {
                    Id = "RC-09",
                    InterruptionType = "ios_phone_call",
                    Platform = "iOS",
                    MissionBeat = "Walking down the ledge path toward Pit A",
                    TimeIntoMissionSeconds = 427,
                    MotionState = "Grounded",
                    Position = new Vector3(56.2f, 10f, 21.9f),
                    Health = 14,
                    LootPickedUp = new[] { "LOOT-01", "LOOT-02", "LOOT-03", "LOOT-04" },
                    ChestsOpened = new[] { "CHEST-01", "CHEST-02" },
                    EnemiesDefeated = new[] { "ENEMY-01", "ENEMY-02", "ENEMY-03", "ENEMY-04" },
                    MissionZone = "Pit A",
                    CapturedOn = "2026-10-20",
                },
                new ResumeState
                {
                    LootPickedUp = new[] { "LOOT-01", "LOOT-02", "LOOT-03", "LOOT-04" },
                    ChestsOpened = new[] { "CHEST-01", "CHEST-02" },
                    EnemiesDefeated = new[] { "ENEMY-01", "ENEMY-02", "ENEMY-03", "ENEMY-04" },
                    Health = 14,
                    Position = new Vector3(56.2f, 10f, 21.9f),
                    IsAlive = true,
                    Phase = MissionPhase.Exploring,
                    EngagedEnemies = new string[0],
                    IsFalling = false,
                })
                .SetName("RC-09");

            // RC-10: Fell off the Pit A ledge path while dodging the creeper
            // Position rule: pit rule, SRP-03 "Pit A near ledge" (58, 10, 22). Falling in Pit A, so not the recorded mid-air (66.75, -6.4, 23.1).
            // Health stays as recorded; the player does not die.
            yield return new TestCaseData(
                new QuitMoment
                {
                    Id = "RC-10",
                    InterruptionType = "switch_sleep_suspend",
                    Platform = "Nintendo Switch",
                    MissionBeat = "Fell off the Pit A ledge path while dodging the creeper",
                    TimeIntoMissionSeconds = 468,
                    MotionState = "Falling",
                    Position = new Vector3(66.75f, -6.4f, 23.1f),
                    Health = 14,
                    LootPickedUp = new[] { "LOOT-01", "LOOT-02", "LOOT-03", "LOOT-04" },
                    ChestsOpened = new[] { "CHEST-01", "CHEST-02" },
                    EnemiesDefeated = new[] { "ENEMY-01", "ENEMY-02", "ENEMY-03", "ENEMY-04" },
                    MissionZone = "Pit A",
                    CapturedOn = "2026-10-21",
                },
                new ResumeState
                {
                    LootPickedUp = new[] { "LOOT-01", "LOOT-02", "LOOT-03", "LOOT-04" },
                    ChestsOpened = new[] { "CHEST-01", "CHEST-02" },
                    EnemiesDefeated = new[] { "ENEMY-01", "ENEMY-02", "ENEMY-03", "ENEMY-04" },
                    Health = 14,
                    Position = new Vector3(58f, 10f, 22f),
                    IsAlive = true,
                    Phase = MissionPhase.Exploring,
                    EngagedEnemies = new string[0],
                    IsFalling = false,
                })
                .SetName("RC-10");

            // RC-11: Fighting the creeper on the Pit A far ledge
            // Position rule: recorded (Motion State "In Combat").
            yield return new TestCaseData(
                new QuitMoment
                {
                    Id = "RC-11",
                    InterruptionType = "other_sudden_shutdown",
                    Platform = "Windows",
                    MissionBeat = "Fighting the creeper on the Pit A far ledge",
                    TimeIntoMissionSeconds = 540,
                    MotionState = "In Combat",
                    Position = new Vector3(88.4f, 10f, 25.6f),
                    Health = 9,
                    LootPickedUp = new[] { "LOOT-01", "LOOT-02", "LOOT-03", "LOOT-04", "LOOT-05" },
                    ChestsOpened = new[] { "CHEST-01", "CHEST-02" },
                    EnemiesDefeated = new[] { "ENEMY-01", "ENEMY-02", "ENEMY-03", "ENEMY-04" },
                    MissionZone = "Pit A",
                    CapturedOn = "2026-10-23",
                },
                new ResumeState
                {
                    LootPickedUp = new[] { "LOOT-01", "LOOT-02", "LOOT-03", "LOOT-04", "LOOT-05" },
                    ChestsOpened = new[] { "CHEST-01", "CHEST-02" },
                    EnemiesDefeated = new[] { "ENEMY-01", "ENEMY-02", "ENEMY-03", "ENEMY-04" },
                    Health = 9,
                    Position = new Vector3(88.4f, 10f, 25.6f),
                    IsAlive = true,
                    Phase = MissionPhase.Exploring,
                    EngagedEnemies = new string[0],
                    IsFalling = false,
                })
                .SetName("RC-11");

            // RC-12: Entering the mineshaft past the Pit A far ledge
            // Position rule: recorded (Motion State "Grounded").
            yield return new TestCaseData(
                new QuitMoment
                {
                    Id = "RC-12",
                    InterruptionType = "ios_phone_call",
                    Platform = "iOS",
                    MissionBeat = "Entering the mineshaft past the Pit A far ledge",
                    TimeIntoMissionSeconds = 612,
                    MotionState = "Grounded",
                    Position = new Vector3(97.3f, 4f, 31.5f),
                    Health = 13,
                    LootPickedUp = new[] { "LOOT-01", "LOOT-02", "LOOT-03", "LOOT-04", "LOOT-05" },
                    ChestsOpened = new[] { "CHEST-01", "CHEST-02" },
                    EnemiesDefeated = new[] { "ENEMY-01", "ENEMY-02", "ENEMY-03", "ENEMY-04", "ENEMY-05" },
                    MissionZone = "Mineshaft",
                    CapturedOn = "2026-10-26",
                },
                new ResumeState
                {
                    LootPickedUp = new[] { "LOOT-01", "LOOT-02", "LOOT-03", "LOOT-04", "LOOT-05" },
                    ChestsOpened = new[] { "CHEST-01", "CHEST-02" },
                    EnemiesDefeated = new[] { "ENEMY-01", "ENEMY-02", "ENEMY-03", "ENEMY-04", "ENEMY-05" },
                    Health = 13,
                    Position = new Vector3(97.3f, 4f, 31.5f),
                    IsAlive = true,
                    Phase = MissionPhase.Exploring,
                    EngagedEnemies = new string[0],
                    IsFalling = false,
                })
                .SetName("RC-12");

            // RC-13: Opening the first chest in the mineshaft
            // Position rule: recorded (Motion State "Opening Chest").
            yield return new TestCaseData(
                new QuitMoment
                {
                    Id = "RC-13",
                    InterruptionType = "switch_sleep_suspend",
                    Platform = "Nintendo Switch",
                    MissionBeat = "Opening the first chest in the mineshaft",
                    TimeIntoMissionSeconds = 688,
                    MotionState = "Opening Chest",
                    Position = new Vector3(104.8f, 3f, 38.2f),
                    Health = 13,
                    LootPickedUp = new[] { "LOOT-01", "LOOT-02", "LOOT-03", "LOOT-04", "LOOT-05" },
                    ChestsOpened = new[] { "CHEST-01", "CHEST-02", "CHEST-03" },
                    EnemiesDefeated = new[] { "ENEMY-01", "ENEMY-02", "ENEMY-03", "ENEMY-04", "ENEMY-05" },
                    MissionZone = "Mineshaft",
                    CapturedOn = "2026-10-27",
                },
                new ResumeState
                {
                    LootPickedUp = new[] { "LOOT-01", "LOOT-02", "LOOT-03", "LOOT-04", "LOOT-05" },
                    ChestsOpened = new[] { "CHEST-01", "CHEST-02", "CHEST-03" },
                    EnemiesDefeated = new[] { "ENEMY-01", "ENEMY-02", "ENEMY-03", "ENEMY-04", "ENEMY-05" },
                    Health = 13,
                    Position = new Vector3(104.8f, 3f, 38.2f),
                    IsAlive = true,
                    Phase = MissionPhase.Exploring,
                    EngagedEnemies = new string[0],
                    IsFalling = false,
                })
                .SetName("RC-13");

            // RC-14: Fighting two cave spiders by the mine cart rails
            // Position rule: recorded (Motion State "In Combat").
            // OPEN QUESTION: SRP-04 applies when there is "no solid floor under the recorded position, such as on the rail
            // deck". The beat is "by the mine cart rails", the Motion State is In Combat (not Grounded), and Y = 2.5 sits
            // between the floors of RC-13 (3) and RC-15 (2). No column says what is under the player. If there is no
            // solid floor, the expected position becomes SRP-04 "Mineshaft entrance" (96, 4, 30.5).
            // Until that is answered the expected position follows the rule above.
            yield return new TestCaseData(
                new QuitMoment
                {
                    Id = "RC-14",
                    InterruptionType = "android_phone_call",
                    Platform = "Android",
                    MissionBeat = "Fighting two cave spiders by the mine cart rails",
                    TimeIntoMissionSeconds = 755,
                    MotionState = "In Combat",
                    Position = new Vector3(112.6f, 2.5f, 44.75f),
                    Health = 8,
                    LootPickedUp = new[] { "LOOT-01", "LOOT-02", "LOOT-03", "LOOT-04", "LOOT-05", "LOOT-06" },
                    ChestsOpened = new[] { "CHEST-01", "CHEST-02", "CHEST-03" },
                    EnemiesDefeated = new[] { "ENEMY-01", "ENEMY-02", "ENEMY-03", "ENEMY-04", "ENEMY-05", "ENEMY-06" },
                    MissionZone = "Mineshaft",
                    CapturedOn = "2026-10-29",
                },
                new ResumeState
                {
                    LootPickedUp = new[] { "LOOT-01", "LOOT-02", "LOOT-03", "LOOT-04", "LOOT-05", "LOOT-06" },
                    ChestsOpened = new[] { "CHEST-01", "CHEST-02", "CHEST-03" },
                    EnemiesDefeated = new[] { "ENEMY-01", "ENEMY-02", "ENEMY-03", "ENEMY-04", "ENEMY-05", "ENEMY-06" },
                    Health = 8,
                    Position = new Vector3(112.6f, 2.5f, 44.75f),
                    IsAlive = true,
                    Phase = MissionPhase.Exploring,
                    EngagedEnemies = new string[0],
                    IsFalling = false,
                })
                .SetName("RC-14")
                .SetCategory(OpenQuestion);

            // RC-15: Walking out of the lower mineshaft tunnel after the second and third chests
            // Position rule: recorded (Motion State "Grounded").
            yield return new TestCaseData(
                new QuitMoment
                {
                    Id = "RC-15",
                    InterruptionType = "other_sudden_shutdown",
                    Platform = "Nintendo Switch",
                    MissionBeat = "Walking out of the lower mineshaft tunnel after the second and third chests",
                    TimeIntoMissionSeconds = 842,
                    MotionState = "Grounded",
                    Position = new Vector3(126.9f, 2f, 55.4f),
                    Health = 10,
                    LootPickedUp = new[] { "LOOT-01", "LOOT-02", "LOOT-03", "LOOT-04", "LOOT-05", "LOOT-06", "LOOT-07", "LOOT-08" },
                    ChestsOpened = new[] { "CHEST-01", "CHEST-02", "CHEST-03", "CHEST-04", "CHEST-05" },
                    EnemiesDefeated = new[] { "ENEMY-01", "ENEMY-02", "ENEMY-03", "ENEMY-04", "ENEMY-05", "ENEMY-06", "ENEMY-07", "ENEMY-08", "ENEMY-09" },
                    MissionZone = "Mineshaft",
                    CapturedOn = "2026-11-02",
                },
                new ResumeState
                {
                    LootPickedUp = new[] { "LOOT-01", "LOOT-02", "LOOT-03", "LOOT-04", "LOOT-05", "LOOT-06", "LOOT-07", "LOOT-08" },
                    ChestsOpened = new[] { "CHEST-01", "CHEST-02", "CHEST-03", "CHEST-04", "CHEST-05" },
                    EnemiesDefeated = new[] { "ENEMY-01", "ENEMY-02", "ENEMY-03", "ENEMY-04", "ENEMY-05", "ENEMY-06", "ENEMY-07", "ENEMY-08", "ENEMY-09" },
                    Health = 10,
                    Position = new Vector3(126.9f, 2f, 55.4f),
                    IsAlive = true,
                    Phase = MissionPhase.Exploring,
                    EngagedEnemies = new string[0],
                    IsFalling = false,
                })
                .SetName("RC-15");

            // RC-16: Fighting the zombie guard on the Pit B rim
            // Position rule: recorded (Motion State "In Combat").
            yield return new TestCaseData(
                new QuitMoment
                {
                    Id = "RC-16",
                    InterruptionType = "ios_phone_call",
                    Platform = "iOS",
                    MissionBeat = "Fighting the zombie guard on the Pit B rim",
                    TimeIntoMissionSeconds = 921,
                    MotionState = "In Combat",
                    Position = new Vector3(133.4f, 4f, 63.1f),
                    Health = 6,
                    LootPickedUp = new[] { "LOOT-01", "LOOT-02", "LOOT-03", "LOOT-04", "LOOT-05", "LOOT-06", "LOOT-07", "LOOT-08" },
                    ChestsOpened = new[] { "CHEST-01", "CHEST-02", "CHEST-03", "CHEST-04", "CHEST-05" },
                    EnemiesDefeated = new[] { "ENEMY-01", "ENEMY-02", "ENEMY-03", "ENEMY-04", "ENEMY-05", "ENEMY-06", "ENEMY-07", "ENEMY-08", "ENEMY-09" },
                    MissionZone = "Pit B",
                    CapturedOn = "2026-11-03",
                },
                new ResumeState
                {
                    LootPickedUp = new[] { "LOOT-01", "LOOT-02", "LOOT-03", "LOOT-04", "LOOT-05", "LOOT-06", "LOOT-07", "LOOT-08" },
                    ChestsOpened = new[] { "CHEST-01", "CHEST-02", "CHEST-03", "CHEST-04", "CHEST-05" },
                    EnemiesDefeated = new[] { "ENEMY-01", "ENEMY-02", "ENEMY-03", "ENEMY-04", "ENEMY-05", "ENEMY-06", "ENEMY-07", "ENEMY-08", "ENEMY-09" },
                    Health = 6,
                    Position = new Vector3(133.4f, 4f, 63.1f),
                    IsAlive = true,
                    Phase = MissionPhase.Exploring,
                    EngagedEnemies = new string[0],
                    IsFalling = false,
                })
                .SetName("RC-16");

            // RC-17: Knocked into Pit B by the zombie guard's hit
            // Position rule: pit rule, SRP-05 "Pit B rim ledge" (132, 4, 62). Falling in Pit B, so not the recorded mid-air (138.15, -11.2, 64.85).
            // Health stays as recorded; the player does not die.
            yield return new TestCaseData(
                new QuitMoment
                {
                    Id = "RC-17",
                    InterruptionType = "android_phone_call",
                    Platform = "Android",
                    MissionBeat = "Knocked into Pit B by the zombie guard's hit",
                    TimeIntoMissionSeconds = 978,
                    MotionState = "Falling",
                    Position = new Vector3(138.15f, -11.2f, 64.85f),
                    Health = 4,
                    LootPickedUp = new[] { "LOOT-01", "LOOT-02", "LOOT-03", "LOOT-04", "LOOT-05", "LOOT-06", "LOOT-07", "LOOT-08" },
                    ChestsOpened = new[] { "CHEST-01", "CHEST-02", "CHEST-03", "CHEST-04", "CHEST-05" },
                    EnemiesDefeated = new[] { "ENEMY-01", "ENEMY-02", "ENEMY-03", "ENEMY-04", "ENEMY-05", "ENEMY-06", "ENEMY-07", "ENEMY-08", "ENEMY-09" },
                    MissionZone = "Pit B",
                    CapturedOn = "2026-11-05",
                },
                new ResumeState
                {
                    LootPickedUp = new[] { "LOOT-01", "LOOT-02", "LOOT-03", "LOOT-04", "LOOT-05", "LOOT-06", "LOOT-07", "LOOT-08" },
                    ChestsOpened = new[] { "CHEST-01", "CHEST-02", "CHEST-03", "CHEST-04", "CHEST-05" },
                    EnemiesDefeated = new[] { "ENEMY-01", "ENEMY-02", "ENEMY-03", "ENEMY-04", "ENEMY-05", "ENEMY-06", "ENEMY-07", "ENEMY-08", "ENEMY-09" },
                    Health = 4,
                    Position = new Vector3(132f, 4f, 62f),
                    IsAlive = true,
                    Phase = MissionPhase.Exploring,
                    EngagedEnemies = new string[0],
                    IsFalling = false,
                })
                .SetName("RC-17");

            // RC-18: Crossing the stepping stones past Pit B after the rim chest
            // Position rule: recorded (Motion State "Grounded").
            yield return new TestCaseData(
                new QuitMoment
                {
                    Id = "RC-18",
                    InterruptionType = "other_sudden_shutdown",
                    Platform = "Android",
                    MissionBeat = "Crossing the stepping stones past Pit B after the rim chest",
                    TimeIntoMissionSeconds = 1064,
                    MotionState = "Grounded",
                    Position = new Vector3(146.2f, 6f, 70.3f),
                    Health = 9,
                    LootPickedUp = new[] { "LOOT-01", "LOOT-02", "LOOT-03", "LOOT-04", "LOOT-05", "LOOT-06", "LOOT-07", "LOOT-08", "LOOT-09" },
                    ChestsOpened = new[] { "CHEST-01", "CHEST-02", "CHEST-03", "CHEST-04", "CHEST-05", "CHEST-06" },
                    EnemiesDefeated = new[] { "ENEMY-01", "ENEMY-02", "ENEMY-03", "ENEMY-04", "ENEMY-05", "ENEMY-06", "ENEMY-07", "ENEMY-08", "ENEMY-09", "ENEMY-10" },
                    MissionZone = "Pit B",
                    CapturedOn = "2026-11-07",
                },
                new ResumeState
                {
                    LootPickedUp = new[] { "LOOT-01", "LOOT-02", "LOOT-03", "LOOT-04", "LOOT-05", "LOOT-06", "LOOT-07", "LOOT-08", "LOOT-09" },
                    ChestsOpened = new[] { "CHEST-01", "CHEST-02", "CHEST-03", "CHEST-04", "CHEST-05", "CHEST-06" },
                    EnemiesDefeated = new[] { "ENEMY-01", "ENEMY-02", "ENEMY-03", "ENEMY-04", "ENEMY-05", "ENEMY-06", "ENEMY-07", "ENEMY-08", "ENEMY-09", "ENEMY-10" },
                    Health = 9,
                    Position = new Vector3(146.2f, 6f, 70.3f),
                    IsAlive = true,
                    Phase = MissionPhase.Exploring,
                    EngagedEnemies = new string[0],
                    IsFalling = false,
                })
                .SetName("RC-18");

            // RC-19: Opening the antechamber chest at the Boss Cavern gate
            // Position rule: recorded (Motion State "Opening Chest").
            // OPEN QUESTION: SRP-06 applies when the player quit "before the boss gate opened". The capture has no column
            // for the gate. The beat is "at the Boss Cavern gate", which suggests the gate was still shut but does not
            // prove it. If it was shut, the expected position becomes SRP-06 "Boss Cavern antechamber" (156, 5.5, 77).
            // Until that is answered the expected position follows the rule above.
            yield return new TestCaseData(
                new QuitMoment
                {
                    Id = "RC-19",
                    InterruptionType = "switch_sleep_suspend",
                    Platform = "Nintendo Switch",
                    MissionBeat = "Opening the antechamber chest at the Boss Cavern gate",
                    TimeIntoMissionSeconds = 1185,
                    MotionState = "Opening Chest",
                    Position = new Vector3(158.75f, 5.5f, 78.6f),
                    Health = 9,
                    LootPickedUp = new[] { "LOOT-01", "LOOT-02", "LOOT-03", "LOOT-04", "LOOT-05", "LOOT-06", "LOOT-07", "LOOT-08", "LOOT-09" },
                    ChestsOpened = new[] { "CHEST-01", "CHEST-02", "CHEST-03", "CHEST-04", "CHEST-05", "CHEST-06", "CHEST-07" },
                    EnemiesDefeated = new[] { "ENEMY-01", "ENEMY-02", "ENEMY-03", "ENEMY-04", "ENEMY-05", "ENEMY-06", "ENEMY-07", "ENEMY-08", "ENEMY-09", "ENEMY-10" },
                    MissionZone = "Boss Cavern",
                    CapturedOn = "2026-11-10",
                },
                new ResumeState
                {
                    LootPickedUp = new[] { "LOOT-01", "LOOT-02", "LOOT-03", "LOOT-04", "LOOT-05", "LOOT-06", "LOOT-07", "LOOT-08", "LOOT-09" },
                    ChestsOpened = new[] { "CHEST-01", "CHEST-02", "CHEST-03", "CHEST-04", "CHEST-05", "CHEST-06", "CHEST-07" },
                    EnemiesDefeated = new[] { "ENEMY-01", "ENEMY-02", "ENEMY-03", "ENEMY-04", "ENEMY-05", "ENEMY-06", "ENEMY-07", "ENEMY-08", "ENEMY-09", "ENEMY-10" },
                    Health = 9,
                    Position = new Vector3(158.75f, 5.5f, 78.6f),
                    IsAlive = true,
                    Phase = MissionPhase.Exploring,
                    EngagedEnemies = new string[0],
                    IsFalling = false,
                })
                .SetName("RC-19")
                .SetCategory(OpenQuestion);

            // RC-20: Fighting the second boss guard inside the Boss Cavern
            // Position rule: recorded (Motion State "In Combat").
            // OPEN QUESTION: SRP-06 applies when the player quit "before the boss gate opened". The capture has no column
            // for the gate. "Inside the Boss Cavern" fighting the second boss guard could be the antechamber side or
            // the arena side of the gate. If the gate was shut, the expected position becomes
            // SRP-06 "Boss Cavern antechamber" (156, 5.5, 77).
            // Until that is answered the expected position follows the rule above.
            yield return new TestCaseData(
                new QuitMoment
                {
                    Id = "RC-20",
                    InterruptionType = "ios_phone_call",
                    Platform = "iOS",
                    MissionBeat = "Fighting the second boss guard inside the Boss Cavern",
                    TimeIntoMissionSeconds = 1342,
                    MotionState = "In Combat",
                    Position = new Vector3(171.4f, 5f, 85.2f),
                    Health = 7,
                    LootPickedUp = new[] { "LOOT-01", "LOOT-02", "LOOT-03", "LOOT-04", "LOOT-05", "LOOT-06", "LOOT-07", "LOOT-08", "LOOT-09", "LOOT-10" },
                    ChestsOpened = new[] { "CHEST-01", "CHEST-02", "CHEST-03", "CHEST-04", "CHEST-05", "CHEST-06", "CHEST-07", "CHEST-08" },
                    EnemiesDefeated = new[] { "ENEMY-01", "ENEMY-02", "ENEMY-03", "ENEMY-04", "ENEMY-05", "ENEMY-06", "ENEMY-07", "ENEMY-08", "ENEMY-09", "ENEMY-10", "ENEMY-11" },
                    MissionZone = "Boss Cavern",
                    CapturedOn = "2026-11-12",
                },
                new ResumeState
                {
                    LootPickedUp = new[] { "LOOT-01", "LOOT-02", "LOOT-03", "LOOT-04", "LOOT-05", "LOOT-06", "LOOT-07", "LOOT-08", "LOOT-09", "LOOT-10" },
                    ChestsOpened = new[] { "CHEST-01", "CHEST-02", "CHEST-03", "CHEST-04", "CHEST-05", "CHEST-06", "CHEST-07", "CHEST-08" },
                    EnemiesDefeated = new[] { "ENEMY-01", "ENEMY-02", "ENEMY-03", "ENEMY-04", "ENEMY-05", "ENEMY-06", "ENEMY-07", "ENEMY-08", "ENEMY-09", "ENEMY-10", "ENEMY-11" },
                    Health = 7,
                    Position = new Vector3(171.4f, 5f, 85.2f),
                    IsAlive = true,
                    Phase = MissionPhase.Exploring,
                    EngagedEnemies = new string[0],
                    IsFalling = false,
                })
                .SetName("RC-20")
                .SetCategory(OpenQuestion);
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
