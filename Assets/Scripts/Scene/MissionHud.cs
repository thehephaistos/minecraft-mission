using UnityEngine;

namespace MissionSlice
{
    /// <summary>
    /// The always-visible state panel of the mission, plus the world labels.
    ///
    /// The panel shows the five saved fields as the mission holds them right now (position,
    /// health, loot ids, chest ids, enemy ids, read through CaptureSaveRecord, the same call a
    /// save uses), the phase, the resumed case and the safe resume point the player stands on.
    /// </summary>
    public sealed class MissionHud : MonoBehaviour
    {
        public const string NotOnSafePoint = "none";

        private const float LabelRange = 45f;

        public MissionSliceDirector director;
        public Camera worldCamera;

        private GUIStyle panelStyle;
        private GUIStyle labelStyle;
        private float styledForScale = -1f;

        /// <summary>The panel text, one field per line.</summary>
        public static string PanelText(MissionSliceDirector director)
        {
            MissionStateMachine mission = director.mission;
            MissionSaveRecord now = mission.CaptureSaveRecord(director.ZoneAt(director.player.transform.position));
            string resumed = MissionResumeLauncher.ResumedCaseId;
            string standingOn = director.StandingOnName;
            string[] engaged = mission.EngagedEnemyIds;

            return "Resumed case: " + (resumed.Length > 0 ? resumed : "none (opened directly)") + "\n"
                + "Phase: " + mission.Phase + (mission.Phase == MissionPhase.Dead ? "  (mission failed, Esc for the menu)" : "") + "\n"
                + "Position: " + now.Position.x.ToString("F2") + ", " + now.Position.y.ToString("F2") + ", " + now.Position.z.ToString("F2")
                + "   Zone: " + (now.MissionZone.Length > 0 ? now.MissionZone : "none") + "\n"
                + "Safe resume point: " + (standingOn.Length > 0 ? standingOn : NotOnSafePoint) + "\n"
                + "Health: " + now.Health + " / " + mission.MaxHealth + "\n"
                + "Loot picked up (" + now.LootPickedUp.Length + "): " + Ids(now.LootPickedUp) + "\n"
                + "Chests opened (" + now.ChestsOpened.Length + "): " + Ids(now.ChestsOpened) + "\n"
                + "Enemies defeated (" + now.EnemiesDefeated.Length + "): " + Ids(now.EnemiesDefeated) + "\n"
                + "Fighting: " + Ids(engaged) + "\n"
                + "WASD/arrows move, Space jump, E open chest, left click or left Ctrl attack, Esc menu";
        }

        private static string Ids(string[] ids)
        {
            return ids.Length == 0 ? "none" : string.Join(" ", ids);
        }

        private void OnGUI()
        {
            if (director == null || director.mission == null || director.player == null)
            {
                return;
            }

            float scale = Mathf.Min(Screen.width / ResumeMenu.ReferenceWidth, Screen.height / ResumeMenu.ReferenceHeight);
            EnsureStyles(scale);

            DrawWorldLabels(scale);

            var panel = new Rect(10f * scale, 10f * scale, 700f * scale, 222f * scale);
            Color previous = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.72f);
            GUI.DrawTexture(panel, Texture2D.whiteTexture);
            GUI.color = previous;
            GUI.Label(new Rect(panel.x + 10f * scale, panel.y + 6f * scale, panel.width - 20f * scale, panel.height - 12f * scale),
                PanelText(director), panelStyle);
        }

        private void DrawWorldLabels(float scale)
        {
            if (worldCamera == null)
            {
                return;
            }

            Vector3 playerPosition = director.player.transform.position;
            foreach (MissionLabel label in MissionLabel.Active)
            {
                if (label == null || label.text.Length == 0
                    || (label.transform.position - playerPosition).sqrMagnitude > LabelRange * LabelRange)
                {
                    continue;
                }

                Vector3 screen = worldCamera.WorldToScreenPoint(label.WorldPosition);
                if (screen.z <= 0f)
                {
                    continue;
                }

                var rect = new Rect(screen.x - 150f * scale, Screen.height - screen.y - 11f * scale, 300f * scale, 22f * scale);
                labelStyle.normal.textColor = Color.black;
                GUI.Label(new Rect(rect.x + 1f, rect.y + 1f, rect.width, rect.height), label.text, labelStyle);
                labelStyle.normal.textColor = label.color;
                GUI.Label(rect, label.text, labelStyle);
            }
        }

        private void EnsureStyles(float scale)
        {
            if (panelStyle != null && Mathf.Approximately(styledForScale, scale))
            {
                return;
            }

            styledForScale = scale;
            panelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.Max(8, Mathf.RoundToInt(14 * scale)),
                alignment = TextAnchor.UpperLeft,
                wordWrap = true,
                richText = false,
            };
            panelStyle.normal.textColor = Color.white;

            labelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.Max(8, Mathf.RoundToInt(13 * scale)),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = false,
            };
        }
    }
}
