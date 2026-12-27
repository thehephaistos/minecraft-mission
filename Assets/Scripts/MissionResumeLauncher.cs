using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MissionSlice
{
    /// <summary>
    /// What the resume menu's buttons do. There is no teleport and no copy of the resume rules
    /// here: a quit moment is written as an ordinary mission save (raw position, motion state,
    /// zone) through MissionSaveStore, and the MissionSlice scene is loaded. MissionAutosave then
    /// loads that save and MissionResume resolves it, exactly as after a real quit.
    /// </summary>
    public static class MissionResumeLauncher
    {
        public const string MenuSceneName = "ResumeMenu";
        public const string LastSaveLabel = "last save";

        /// <summary>
        /// What the running mission was resumed from: a Resume Case ID ("RC-01" to "RC-20"),
        /// <see cref="LastSaveLabel"/> for "Continue last save", or "" when the scene was opened
        /// without the menu. Shown on the state panel. Not saved: after a relaunch it is "".
        /// </summary>
        public static string ResumedCaseId { get; private set; } = "";

        /// <summary>
        /// The save a quit at this moment would have left: the five saved fields as recorded, the
        /// raw (possibly mid-air) position, the motion state and the mission zone.
        /// </summary>
        public static MissionSaveRecord ToSaveRecord(QuitMoment quit)
        {
            if (quit == null) throw new ArgumentNullException(nameof(quit));

            if (!MissionResume.TryParseMotionState(quit.MotionState, out MissionMotionState motion))
            {
                throw new ArgumentException(quit.Id + ": unknown motion state '" + quit.MotionState + "'.");
            }

            return new MissionSaveRecord
            {
                LootPickedUp = Copy(quit.LootPickedUp),
                ChestsOpened = Copy(quit.ChestsOpened),
                EnemiesDefeated = Copy(quit.EnemiesDefeated),
                Health = quit.Health,
                Position = quit.Position,
                MotionState = motion,
                MissionZone = quit.MissionZone ?? "",
                IsDead = false,
            };
        }

        /// <summary>
        /// The menu's Continue: writes the quit moment as the mission save and loads the mission.
        /// False (nothing loaded) if the save could not be written.
        /// </summary>
        public static bool ContinueCase(QuitMoment quit)
        {
            if (!MissionSaveStore.TrySave(ToSaveRecord(quit)))
            {
                return false;
            }

            ResumedCaseId = quit.Id;
            SceneManager.LoadScene(MissionStateMachine.SceneName);
            return true;
        }

        /// <summary>The menu's "Continue last save": loads the mission with whatever mission_save.dat holds.</summary>
        public static void ContinueLastSave()
        {
            ResumedCaseId = LastSaveLabel;
            SceneManager.LoadScene(MissionStateMachine.SceneName);
        }

        /// <summary>True when mission_save.dat exists and passes the load checks.</summary>
        public static bool HasValidLastSave()
        {
            return MissionSaveStore.TryLoad(out MissionSaveRecord _);
        }

        /// <summary>Back to the resume menu from the mission. Does not save: leaving is not an autosave moment.</summary>
        public static void ReturnToMenu()
        {
            SceneManager.LoadScene(MenuSceneName);
        }

        private static string[] Copy(string[] ids)
        {
            return ids == null ? new string[0] : (string[])ids.Clone();
        }
    }
}
