// SavePlatform.cs
//
// Shared save-storage layer for Minecraft missions. Every mission save system
// writes its files through SavePlatform and listens to SavePlatform.OnSuspending
// to autosave before the platform shuts the game down.
//
// Owners: Mateo Ferreira (Nintendo Switch) and Hana Kobayashi (iOS / Android).
// Gameplay code must not call System.IO directly. Use the primitives below so
// the Switch commit and the test fault hook apply to every save.

using System;
using System.IO;
using UnityEngine;

namespace Minecraft.Mission.Platform
{
    /// <summary>Why the platform is about to suspend or close the game.</summary>
    public enum SuspendReason
    {
        SwitchSleepSuspend,
        IosPhoneCall,
        AndroidPhoneCall,
        OtherSuddenShutdown
    }

    /// <summary>Thrown by WriteBytes when a test asks it to fake a shutdown mid-write.</summary>
    public sealed class SimulatedShutdownException : IOException
    {
        public SimulatedShutdownException(string fileName, int bytesWritten, int bytesRequested)
            : base($"Simulated shutdown while writing '{fileName}': {bytesWritten} of {bytesRequested} bytes written.")
        {
        }
    }

    public static class SavePlatform
    {
        public const string LiveSaveFileName = "mission_save.dat";
        public const string TempSaveFileName = "mission_save.tmp";

        private static string _saveDirectoryOverride;

        /// <summary>
        /// Folder that holds the mission save files. Set it to a temp folder in tests;
        /// set it back to null to return to Application.persistentDataPath.
        /// </summary>
        public static string SaveDirectory
        {
            get => _saveDirectoryOverride ?? Path.Combine(Application.persistentDataPath, "missions");
            set => _saveDirectoryOverride = value;
        }

        /// <summary>
        /// Set by the Switch bootstrap. On Switch, file writes sit in a journal until
        /// they are committed. A write that is never committed is lost when the console
        /// sleeps, even if WriteBytes and Move both returned without error.
        /// </summary>
        public static Action PlatformCommitHook;

#if UNITY_EDITOR
        /// <summary>
        /// Editor and test only. When set, the next WriteBytes writes this many bytes,
        /// leaves the truncated file on disk, clears this field and throws
        /// SimulatedShutdownException.
        /// </summary>
        public static int? SimulatedCutOffAfterBytes;
#endif

        /// <summary>
        /// Raised when the platform is about to suspend or close the game. The float is
        /// the write-time budget in seconds. Measured by Platform Engineering:
        ///
        ///   Reason                 Budget   Notes
        ///   SwitchSleepSuspend     1.0 s    Commit() must finish inside the budget.
        ///   AndroidPhoneCall       0.75 s   Activity may be destroyed after onPause.
        ///   IosPhoneCall           0.5 s    The app is often paused and then killed
        ///                                   without OnApplicationQuit ever firing, so
        ///                                   this event is the last chance to save.
        ///   OtherSuddenShutdown    0.5 s    Quit, focus loss and anything else.
        /// </summary>
        public static event Action<SuspendReason, float> OnSuspending;

        public static void WriteBytes(string fileName, byte[] data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));

            Directory.CreateDirectory(SaveDirectory);
            int bytesToWrite = data.Length;
            bool cutOff = false;

#if UNITY_EDITOR
            if (SimulatedCutOffAfterBytes.HasValue)
            {
                bytesToWrite = Math.Max(0, Math.Min(SimulatedCutOffAfterBytes.Value, data.Length));
                SimulatedCutOffAfterBytes = null;
                cutOff = true;
            }
#endif

            using (var stream = new FileStream(PathFor(fileName), FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(data, 0, bytesToWrite);
                stream.Flush(true);
            }

            if (cutOff)
            {
                throw new SimulatedShutdownException(fileName, bytesToWrite, data.Length);
            }
        }

        public static byte[] ReadBytes(string fileName)
        {
            return File.ReadAllBytes(PathFor(fileName));
        }

        public static bool Exists(string fileName)
        {
            return File.Exists(PathFor(fileName));
        }

        public static void Delete(string fileName)
        {
            string path = PathFor(fileName);
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }

        /// <summary>
        /// Renames one save file to another. With overwrite, an existing destination is
        /// replaced in a single rename on the platforms we ship, so there is no moment
        /// when neither file exists. Call Commit() afterwards.
        /// </summary>
        public static void Move(string from, string to, bool overwrite)
        {
            string source = PathFor(from);
            string destination = PathFor(to);

            if (!File.Exists(source))
            {
                throw new FileNotFoundException($"Cannot move '{from}': file not found.", source);
            }

            if (File.Exists(destination))
            {
                if (!overwrite)
                {
                    throw new IOException($"Cannot move '{from}' to '{to}': destination exists.");
                }
                File.Replace(source, destination, null);
                return;
            }

            File.Move(source, destination);
        }

        /// <summary>
        /// Makes finished writes durable. Does nothing in the editor and on mobile.
        /// On Switch it calls PlatformCommitHook.
        /// </summary>
        public static void Commit()
        {
#if UNITY_SWITCH && !UNITY_EDITOR
            if (PlatformCommitHook == null)
            {
                throw new InvalidOperationException("SavePlatform.PlatformCommitHook is not set. The Switch bootstrap must set it before any save.");
            }
            PlatformCommitHook();
#endif
        }

        internal static void RaiseSuspending(SuspendReason reason)
        {
            OnSuspending?.Invoke(reason, BudgetSecondsFor(reason));
        }

        private static float BudgetSecondsFor(SuspendReason reason)
        {
            switch (reason)
            {
                case SuspendReason.SwitchSleepSuspend: return 1.0f;
                case SuspendReason.AndroidPhoneCall: return 0.75f;
                case SuspendReason.IosPhoneCall: return 0.5f;
                default: return 0.5f;
            }
        }

        private static string PathFor(string fileName)
        {
            if (string.IsNullOrEmpty(fileName)) throw new ArgumentException("File name is required.", nameof(fileName));
            return Path.Combine(SaveDirectory, fileName);
        }
    }

    /// <summary>
    /// Turns Unity lifecycle callbacks into SavePlatform.OnSuspending. Installed
    /// automatically when the game starts; raises the event once per suspend.
    /// </summary>
    public sealed class SavePlatformLifecycle : MonoBehaviour
    {
        private bool _suspendRaised;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            var host = new GameObject(nameof(SavePlatformLifecycle));
            host.AddComponent<SavePlatformLifecycle>();
            DontDestroyOnLoad(host);
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused) RaiseOnce(ReasonForPlatform());
            else _suspendRaised = false;
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus) RaiseOnce(ReasonForPlatform());
            else _suspendRaised = false;
        }

        private void OnApplicationQuit()
        {
            RaiseOnce(SuspendReason.OtherSuddenShutdown);
        }

        private void RaiseOnce(SuspendReason reason)
        {
            if (_suspendRaised) return;
            _suspendRaised = true;
            SavePlatform.RaiseSuspending(reason);
        }

        private static SuspendReason ReasonForPlatform()
        {
            switch (Application.platform)
            {
                case RuntimePlatform.Switch: return SuspendReason.SwitchSleepSuspend;
                case RuntimePlatform.IPhonePlayer: return SuspendReason.IosPhoneCall;
                case RuntimePlatform.Android: return SuspendReason.AndroidPhoneCall;
                default: return SuspendReason.OtherSuddenShutdown;
            }
        }
    }
}