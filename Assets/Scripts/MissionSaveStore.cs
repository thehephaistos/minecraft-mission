using System;
using Minecraft.Mission.Platform;
using UnityEngine;

namespace MissionSlice
{
    /// <summary>
    /// Reads and writes the mission save through SavePlatform, the only route to the disk.
    ///
    /// Write order (never changes): build all bytes in memory, WriteBytes to the temp file,
    /// Move the temp file over the live file, Commit. The live file is only ever replaced by a
    /// complete temp file, so a shutdown at any instant leaves the last good save in place.
    /// </summary>
    public static class MissionSaveStore
    {
        /// <summary>
        /// Writes one save, synchronously. False if any step failed; the sequence stops at the
        /// failing step and the live file is left exactly as it was. Never throws.
        /// </summary>
        public static bool TrySave(byte[] saveBytes)
        {
            if (saveBytes == null)
            {
                Debug.LogError("[MissionSave] Save failed: no bytes to write.");
                return false;
            }

            string step = "WriteBytes";
            try
            {
                SavePlatform.WriteBytes(SavePlatform.TempSaveFileName, saveBytes);
                step = "Move";
                SavePlatform.Move(SavePlatform.TempSaveFileName, SavePlatform.LiveSaveFileName, overwrite: true);
                step = "Commit";
                SavePlatform.Commit();
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError("[MissionSave] Save failed at " + step + "; the previous save is untouched. "
                    + e.GetType().Name + ": " + e.Message);
                return false;
            }
        }

        public static bool TrySave(MissionSaveRecord record)
        {
            byte[] bytes;
            try
            {
                bytes = MissionSaveFormat.Serialize(record);
            }
            catch (Exception e)
            {
                Debug.LogError("[MissionSave] Save failed while building the bytes; nothing was written. "
                    + e.GetType().Name + ": " + e.Message);
                return false;
            }

            return TrySave(bytes);
        }

        /// <summary>
        /// Loads the live save. Deletes a leftover temp file first (it is never read). False, with
        /// a logged warning, when there is no live save or it fails the version, length or
        /// checksum check: the caller starts the mission fresh. Never throws.
        /// </summary>
        public static bool TryLoad(out MissionSaveRecord record)
        {
            record = null;

            try
            {
                if (SavePlatform.Exists(SavePlatform.TempSaveFileName))
                {
                    SavePlatform.Delete(SavePlatform.TempSaveFileName);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[MissionSave] Could not delete the leftover temp save. "
                    + e.GetType().Name + ": " + e.Message);
            }

            try
            {
                if (!SavePlatform.Exists(SavePlatform.LiveSaveFileName))
                {
                    Debug.LogWarning("[MissionSave] No mission save found; starting the mission fresh.");
                    return false;
                }

                byte[] bytes = SavePlatform.ReadBytes(SavePlatform.LiveSaveFileName);
                if (!MissionSaveFormat.TryDeserialize(bytes, out record, out string problem))
                {
                    Debug.LogWarning("[MissionSave] Mission save is invalid (" + problem
                        + "); starting the mission fresh.");
                    record = null;
                    return false;
                }

                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[MissionSave] Mission save could not be read; starting the mission fresh. "
                    + e.GetType().Name + ": " + e.Message);
                record = null;
                return false;
            }
        }
    }
}
