using System.Collections.Generic;
using UnityEngine;

namespace MissionSlice
{
    /// <summary>
    /// The resume menu, shown when the build starts (scene "ResumeMenu").
    ///
    /// Lists the 20 quit moments of <see cref="ResumeCases"/> (the same objects the tests use; the
    /// menu has no data of its own), one row each, all on screen at once: the layout is defined
    /// on a 1280x720 reference and scaled to the window. Pick a row with the mouse or the arrow
    /// keys, then Continue (button or Enter). "Continue last save" resumes mission_save.dat as it
    /// is and is disabled when there is no valid save.
    ///
    /// What the buttons do is in <see cref="MissionResumeLauncher"/>.
    /// </summary>
    public sealed class ResumeMenu : MonoBehaviour
    {
        public const string ContinueLabel = "Continue";
        public const string ContinueLastSaveLabel = "Continue last save";

        public const float ReferenceWidth = 1280f;
        public const float ReferenceHeight = 720f;

        private const float FirstRowY = 70f;
        private const float RowPitch = 26f;
        private const float RowHeight = 25f;

        public static ResumeMenu Current { get; private set; }

        /// <summary>The quit moments the menu lists. This is ResumeCases.All itself, not a copy.</summary>
        public IReadOnlyList<ResumeCase> Entries => ResumeCases.All;

        public int SelectedIndex { get; private set; }

        public ResumeCase Selected => Entries[SelectedIndex];

        /// <summary>True when mission_save.dat holds a valid save; decides whether "Continue last save" is enabled.</summary>
        public bool LastSaveAvailable { get; private set; }

        /// <summary>Shown under the list when Continue could not write the save.</summary>
        public string Message { get; private set; } = "";

        private GUIStyle titleStyle;
        private GUIStyle headerStyle;
        private GUIStyle rowStyle;
        private GUIStyle selectedRowStyle;
        private GUIStyle buttonStyle;
        private GUIStyle hintStyle;
        private float styledForScale = -1f;

        // ---- layout, in 1280x720 reference units ----

        public static Rect RowRect(int index)
        {
            return new Rect(40f, FirstRowY + index * RowPitch, 1200f, RowHeight);
        }

        public static Rect SelectionSummaryRect => new Rect(40f, 598f, 1200f, 24f);

        public static Rect ContinueButtonRect => new Rect(40f, 630f, 260f, 44f);

        public static Rect ContinueLastSaveButtonRect => new Rect(320f, 630f, 320f, 44f);

        public static Rect QuitButtonRect => new Rect(1100f, 630f, 140f, 44f);

        /// <summary>The four texts of one row: Resume Case ID, mission beat, mission zone, motion state.</summary>
        public static string[] RowColumns(QuitMoment quit)
        {
            return new[] { quit.Id, quit.MissionBeat, quit.MissionZone, quit.MotionState };
        }

        // ---- actions (also what the keyboard and the buttons call) ----

        public void Select(int index)
        {
            SelectedIndex = Mathf.Clamp(index, 0, Entries.Count - 1);
        }

        public void MoveSelection(int delta)
        {
            Select(SelectedIndex + delta);
        }

        /// <summary>The Continue button: resume the mission at the selected quit moment.</summary>
        public bool PressContinue()
        {
            bool started = MissionResumeLauncher.ContinueCase(Selected.Quit);
            Message = started ? "" : "Could not write the save for " + Selected.Id + "; see the log.";
            return started;
        }

        /// <summary>The "Continue last save" button. Does nothing while it is disabled.</summary>
        public bool PressContinueLastSave()
        {
            if (!LastSaveAvailable)
            {
                return false;
            }

            MissionResumeLauncher.ContinueLastSave();
            return true;
        }

        public void RefreshLastSaveAvailable()
        {
            LastSaveAvailable = MissionResumeLauncher.HasValidLastSave();
        }

        // ---- Unity ----

        private void Awake()
        {
            Current = this;
        }

        private void Start()
        {
            RefreshLastSaveAvailable();
            Debug.Log("[ResumeMenu] Showing " + Entries.Count + " quit moments, "
                + Entries[0].Id + " to " + Entries[Entries.Count - 1].Id
                + ". Continue last save " + (LastSaveAvailable ? "enabled" : "disabled") + ".");
        }

        private void OnDestroy()
        {
            if (Current == this)
            {
                Current = null;
            }
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (hasFocus)
            {
                RefreshLastSaveAvailable();
            }
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W))
            {
                MoveSelection(-1);
            }

            if (Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.S))
            {
                MoveSelection(1);
            }

            if (Input.GetKeyDown(KeyCode.Home))
            {
                Select(0);
            }

            if (Input.GetKeyDown(KeyCode.End))
            {
                Select(Entries.Count - 1);
            }

            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
            {
                PressContinue();
            }
            else if (Input.GetKeyDown(KeyCode.L))
            {
                PressContinueLastSave();
            }
        }

        private void OnGUI()
        {
            float scale = Mathf.Min(Screen.width / ReferenceWidth, Screen.height / ReferenceHeight);
            var origin = new Vector2(
                (Screen.width - ReferenceWidth * scale) * 0.5f,
                (Screen.height - ReferenceHeight * scale) * 0.5f);
            EnsureStyles(scale);

            Fill(new Rect(0f, 0f, Screen.width, Screen.height), new Color(0.07f, 0.08f, 0.10f));

            GUI.Label(Scaled(new Rect(40f, 8f, 800f, 32f), scale, origin),
                "MissionSlice: resume menu", titleStyle);
            GUI.Label(Scaled(new Rect(840f, 14f, 400f, 24f), scale, origin),
                Entries.Count + " quit moments", hintStyle);

            DrawColumns(new Rect(40f, 44f, 1200f, 22f), scale, origin,
                new[] { "Case", "Mission beat", "Zone", "Motion state" }, headerStyle, false);

            for (int i = 0; i < Entries.Count; i++)
            {
                Rect row = RowRect(i);
                Rect screenRow = Scaled(row, scale, origin);
                bool selected = i == SelectedIndex;

                if (selected)
                {
                    Fill(screenRow, new Color(1f, 0.78f, 0.10f));
                }
                else if (i % 2 == 1)
                {
                    Fill(screenRow, new Color(1f, 1f, 1f, 0.04f));
                }

                DrawColumns(row, scale, origin, RowColumns(Entries[i].Quit),
                    selected ? selectedRowStyle : rowStyle, selected);

                if (GUI.Button(screenRow, GUIContent.none, GUIStyle.none))
                {
                    Select(i);
                }
            }

            QuitMoment quit = Selected.Quit;
            string summary = Message.Length > 0
                ? Message
                : "Selected: " + quit.Id + "   " + quit.MissionBeat + "   (" + quit.MissionZone + ", " + quit.MotionState + ")";
            GUI.Label(Scaled(SelectionSummaryRect, scale, origin), summary, headerStyle);

            if (GUI.Button(Scaled(ContinueButtonRect, scale, origin), ContinueLabel, buttonStyle))
            {
                PressContinue();
            }

            bool wasEnabled = GUI.enabled;
            GUI.enabled = LastSaveAvailable;
            string lastSaveText = LastSaveAvailable ? ContinueLastSaveLabel : ContinueLastSaveLabel + " (no valid save)";
            if (GUI.Button(Scaled(ContinueLastSaveButtonRect, scale, origin), lastSaveText, buttonStyle))
            {
                PressContinueLastSave();
            }

            GUI.enabled = wasEnabled;

            if (GUI.Button(Scaled(QuitButtonRect, scale, origin), "Quit", buttonStyle))
            {
                Application.Quit();
            }

            GUI.Label(Scaled(new Rect(40f, 684f, 1200f, 24f), scale, origin),
                "Mouse: click a row, then Continue.   Keyboard: Up/Down (or W/S), Home, End to pick, Enter = Continue, L = Continue last save.",
                hintStyle);
        }

        private void DrawColumns(Rect row, float scale, Vector2 origin, string[] texts, GUIStyle style, bool marked)
        {
            if (marked)
            {
                GUI.Label(Scaled(new Rect(row.x + 4f, row.y, 20f, row.height), scale, origin), ">", style);
            }

            GUI.Label(Scaled(new Rect(row.x + 24f, row.y, 76f, row.height), scale, origin), texts[0], style);
            GUI.Label(Scaled(new Rect(row.x + 100f, row.y, 680f, row.height), scale, origin), texts[1], style);
            GUI.Label(Scaled(new Rect(row.x + 790f, row.y, 190f, row.height), scale, origin), texts[2], style);
            GUI.Label(Scaled(new Rect(row.x + 990f, row.y, 200f, row.height), scale, origin), texts[3], style);
        }

        private static Rect Scaled(Rect reference, float scale, Vector2 origin)
        {
            return new Rect(origin.x + reference.x * scale, origin.y + reference.y * scale,
                reference.width * scale, reference.height * scale);
        }

        private static void Fill(Rect rect, Color color)
        {
            Color previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = previous;
        }

        private void EnsureStyles(float scale)
        {
            if (titleStyle != null && Mathf.Approximately(styledForScale, scale))
            {
                return;
            }

            styledForScale = scale;
            var light = new Color(0.90f, 0.92f, 0.95f);

            titleStyle = Text(22, scale, light, FontStyle.Bold);
            headerStyle = Text(15, scale, new Color(0.60f, 0.80f, 1f), FontStyle.Bold);
            rowStyle = Text(15, scale, light, FontStyle.Normal);
            selectedRowStyle = Text(15, scale, Color.black, FontStyle.Bold);
            hintStyle = Text(13, scale, new Color(0.65f, 0.68f, 0.72f), FontStyle.Normal);

            buttonStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = Mathf.Max(8, Mathf.RoundToInt(17 * scale)),
                fontStyle = FontStyle.Bold,
            };
        }

        private static GUIStyle Text(int size, float scale, Color color, FontStyle fontStyle)
        {
            var style = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.Max(8, Mathf.RoundToInt(size * scale)),
                fontStyle = fontStyle,
                alignment = TextAnchor.MiddleLeft,
                clipping = TextClipping.Clip,
                wordWrap = false,
                padding = new RectOffset(0, 0, 0, 0),
            };
            style.normal.textColor = color;
            return style;
        }
    }
}
