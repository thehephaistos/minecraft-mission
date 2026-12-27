using UnityEngine;

namespace MissionSlice
{
    /// <summary>
    /// An enemy of the mission, keyed by its ENEMY id. It stands still, engages the player who
    /// comes within <see cref="EngageRadius"/> (MissionStateMachine.EngageEnemy) and then hits
    /// for 1 health every 1.5 s while the player stays in reach. Three hits from the player
    /// defeat it. What it shows always follows the mission state: a defeated enemy is gone,
    /// including right after a resume. Its hit points are not saved; an undefeated enemy comes
    /// back at full strength and unengaged.
    /// </summary>
    public sealed class MissionEnemy : MonoBehaviour
    {
        public const float EngageRadius = 3f;
        public const float AttackReach = 3.5f;
        public const float SecondsBetweenHits = 1.5f;
        public const int HitDamage = 1;
        public const int StartingHitPoints = 3;

        public string enemyId = "";
        public MissionStateMachine mission;
        public Transform player;
        public GameObject visual;
        public MissionLabel label;

        private int hitPoints = StartingHitPoints;
        private float secondsSinceHit;

        /// <summary>True when the enemy is not shown in the scene any more.</summary>
        public bool IsShownGone => visual == null || !visual.activeSelf;

        public bool IsDefeated => mission != null && mission.IsEnemyDefeated(enemyId);

        public float DistanceTo(Vector3 position)
        {
            return Vector3.Distance(position, transform.position);
        }

        /// <summary>One hit from the player. The third defeats the enemy.</summary>
        public void TakeHit()
        {
            if (mission == null || IsDefeated)
            {
                return;
            }

            hitPoints--;
            if (hitPoints <= 0)
            {
                mission.DefeatEnemy(enemyId);
            }

            Refresh();
        }

        public void Refresh()
        {
            if (mission == null)
            {
                return;
            }

            bool defeated = mission.IsEnemyDefeated(enemyId);
            if (visual != null)
            {
                visual.SetActive(!defeated);
            }

            if (label != null)
            {
                label.enabled = !defeated;
                label.text = enemyId + (mission.IsEnemyEngaged(enemyId) ? " (fighting, " + hitPoints + " hp)" : "");
            }
        }

        private void Update()
        {
            if (mission == null)
            {
                return;
            }

            bool missionRunning = mission.Phase != MissionPhase.Dead && mission.Phase != MissionPhase.Complete;
            if (player != null && missionRunning && !mission.IsEnemyDefeated(enemyId))
            {
                float distance = DistanceTo(player.position);
                if (distance <= EngageRadius)
                {
                    mission.EngageEnemy(enemyId);
                }

                if (mission.IsEnemyEngaged(enemyId))
                {
                    secondsSinceHit += Time.deltaTime;
                    if (secondsSinceHit >= SecondsBetweenHits && distance <= AttackReach)
                    {
                        secondsSinceHit = 0f;
                        mission.ApplyDamage(HitDamage);
                    }
                }
            }

            Refresh();
        }
    }
}
