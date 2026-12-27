using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace MissionSlice.Tests
{
    /// <summary>
    /// The resume menu's quit moments against the committed resume cases (ResumeCaseTests.Cases(),
    /// what the RC tests run on), field by field. Today both read MissionSlice.ResumeCases, so
    /// this holds by construction; it fails as soon as the menu or the tests are given data of
    /// their own that differs in any field.
    /// </summary>
    public class ResumeMenuDataTests
    {
        private GameObject menuObject;

        [TearDown]
        public void TearDown()
        {
            if (menuObject != null)
            {
                Object.DestroyImmediate(menuObject);
            }
        }

        [Test]
        public void MenuEntries_MatchTheCommittedResumeCases_InEveryField()
        {
            menuObject = new GameObject("ResumeMenu under test");
            ResumeMenu menu = menuObject.AddComponent<ResumeMenu>();

            var committed = new List<TestCaseData>(ResumeCaseTests.Cases());
            Assert.That(committed.Count, Is.EqualTo(20), "committed resume cases");
            Assert.That(menu.Entries.Count, Is.EqualTo(20), "menu entries");

            for (int i = 0; i < committed.Count; i++)
            {
                string id = "RC-" + (i + 1).ToString("00");
                var quit = (QuitMoment)committed[i].Arguments[0];
                var expected = (ResumeState)committed[i].Arguments[1];
                QuitMoment listed = menu.Entries[i].Quit;

                Assert.That(committed[i].TestName, Is.EqualTo(id), "test name of case " + (i + 1));
                Assert.That(quit.Id, Is.EqualTo(id), "Resume Case ID of case " + (i + 1));

                // Every field of the quit moment.
                Assert.That(listed.Id, Is.EqualTo(quit.Id), id + " Id");
                Assert.That(listed.InterruptionType, Is.EqualTo(quit.InterruptionType), id + " InterruptionType");
                Assert.That(listed.Platform, Is.EqualTo(quit.Platform), id + " Platform");
                Assert.That(listed.MissionBeat, Is.EqualTo(quit.MissionBeat), id + " MissionBeat");
                Assert.That(listed.TimeIntoMissionSeconds, Is.EqualTo(quit.TimeIntoMissionSeconds), id + " TimeIntoMissionSeconds");
                Assert.That(listed.MotionState, Is.EqualTo(quit.MotionState), id + " MotionState");
                Assert.That(listed.Position == quit.Position && listed.Position.Equals(quit.Position), Is.True, id + " Position");
                Assert.That(listed.Health, Is.EqualTo(quit.Health), id + " Health");
                Assert.That(listed.LootPickedUp, Is.EqualTo(quit.LootPickedUp), id + " LootPickedUp");
                Assert.That(listed.ChestsOpened, Is.EqualTo(quit.ChestsOpened), id + " ChestsOpened");
                Assert.That(listed.EnemiesDefeated, Is.EqualTo(quit.EnemiesDefeated), id + " EnemiesDefeated");
                Assert.That(listed.MissionZone, Is.EqualTo(quit.MissionZone), id + " MissionZone");
                Assert.That(listed.CapturedOn, Is.EqualTo(quit.CapturedOn), id + " CapturedOn");

                // What the menu shows for it.
                Assert.That(ResumeMenu.RowColumns(listed),
                    Is.EqualTo(new[] { id, quit.MissionBeat, quit.MissionZone, quit.MotionState }), id + " menu row");

                // What Continue writes for it: the committed quit moment as a save, nothing resolved yet.
                MissionSaveRecord written = MissionResumeLauncher.ToSaveRecord(listed);
                Assert.That(MissionResume.TryParseMotionState(quit.MotionState, out MissionMotionState motion), Is.True, id + " motion state parses");
                Assert.That(written.Position.Equals(quit.Position), Is.True, id + " save holds the raw position");
                Assert.That(written.MotionState, Is.EqualTo(motion), id + " save motion state");
                Assert.That(written.MissionZone, Is.EqualTo(quit.MissionZone), id + " save zone");
                Assert.That(written.Health, Is.EqualTo(quit.Health), id + " save health");
                Assert.That(written.LootPickedUp, Is.EqualTo(quit.LootPickedUp), id + " save loot");
                Assert.That(written.ChestsOpened, Is.EqualTo(quit.ChestsOpened), id + " save chests");
                Assert.That(written.EnemiesDefeated, Is.EqualTo(quit.EnemiesDefeated), id + " save enemies");
                Assert.That(written.IsDead, Is.False, id + " save is not dead");

                // The expected state the PlayMode tests assert on is the committed one too.
                Assert.That(ResumeCases.Find(id).Expected, Is.SameAs(expected), id + " expected state");
            }
        }
    }
}
