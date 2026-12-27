using UnityEngine;

namespace MissionSlice
{
    /// <summary>
    /// Greybox player movement: walk, jump, fall, attack. Just enough to exercise the mission
    /// state machine and its saves.
    ///
    /// The player's transform is at the feet. Movement is kinematic and reads the level through
    /// physics raycasts against its colliders; every collider in the scene is ground or wall
    /// (loot, chests, enemies and markers have none). Each frame the controller reports what it
    /// found to the state machine: SetGrounded, SetNearPit (inside a MissionPitVolume) and, on
    /// landing on a MissionPitFloor, ReportPitFloorContact. It runs before MissionStateMachine so
    /// the state machine evaluates the same frame's reports.
    ///
    /// The controller never decides a position on its own after a load: it starts from wherever
    /// the transform is (MissionAutosave puts the resume position there) and only snaps to ground
    /// that is already under the feet.
    ///
    /// Jump and attack come from the state machine's input buffer ("Jump" = Space, "Attack" =
    /// left mouse button or left Ctrl), movement from the Horizontal/Vertical axes (WASD, arrows).
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed class MissionPlayerController : MonoBehaviour
    {
        public const float MoveSpeed = 6f;
        public const float JumpSpeed = 8f;
        public const float Gravity = -24f;
        public const float TerminalFallSpeed = -40f;
        public const float StepHeight = 0.6f;
        public const float AttackReach = 3.5f;

        private const float GroundSnap = 0.55f;
        private const float WallProbe = 0.25f;
        private const float HeadHeight = 1.6f;
        private const float KeepHeightWithin = 0.002f;
        private const float MaxStepSeconds = 1f / 60f;

        public MissionStateMachine mission;
        public MissionPitVolume[] pits = new MissionPitVolume[0];
        public MissionEnemy[] enemies = new MissionEnemy[0];

        /// <summary>World direction of "forward" on the Vertical axis (the camera looks along it).</summary>
        public Vector3 forward = new Vector3(0.4f, 0f, 0.92f);

        /// <summary>For tests: when set, replaces the movement axes (x = right, y = forward).</summary>
        public Vector2? MoveOverride;

        /// <summary>For tests: jump on the next frame, as if Space had been pressed.</summary>
        public bool JumpOverride;

        private float verticalVelocity;
        private bool grounded = true;

        public bool IsGrounded => grounded;

        /// <summary>True while the feet are inside a pit volume.</summary>
        public bool IsInPitVolume { get; private set; }

        private void Update()
        {
            if (mission == null)
            {
                return;
            }

            bool dead = mission.Phase == MissionPhase.Dead;
            Vector3 wish = Vector3.zero;
            bool jump = false;

            if (!dead)
            {
                Vector2 axes = MoveOverride ?? new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
                Vector3 ahead = new Vector3(forward.x, 0f, forward.z).normalized;
                Vector3 right = new Vector3(ahead.z, 0f, -ahead.x);
                wish = Vector3.ClampMagnitude(right * axes.x + ahead * axes.y, 1f);

                jump = mission.ConsumeBufferedInput("Jump") || JumpOverride;
                JumpOverride = false;

                // Always taken off the buffer, so a swing at nothing does not block the next jump.
                if (mission.ConsumeBufferedInput("Attack"))
                {
                    Attack();
                }
            }

            bool landedOnPitFloor = false;
            float remaining = Time.deltaTime;
            while (remaining > 0f)
            {
                float dt = Mathf.Min(remaining, MaxStepSeconds);
                remaining -= dt;
                landedOnPitFloor |= Step(dt, wish, ref jump);
            }

            IsInPitVolume = InPitVolume(transform.position);
            mission.SetNearPit(IsInPitVolume);
            if (landedOnPitFloor)
            {
                mission.ReportPitFloorContact();
            }

            mission.SetGrounded(grounded);
        }

        /// <summary>Hits the nearest undefeated enemy within reach.</summary>
        public void Attack()
        {
            MissionEnemy nearest = null;
            float nearestDistance = AttackReach;
            foreach (MissionEnemy enemy in enemies)
            {
                if (enemy == null || enemy.IsDefeated)
                {
                    continue;
                }

                float distance = enemy.DistanceTo(transform.position);
                if (distance <= nearestDistance)
                {
                    nearest = enemy;
                    nearestDistance = distance;
                }
            }

            if (nearest != null)
            {
                nearest.TakeHit();
            }
        }

        // One movement step. Returns true if the player landed on a pit floor in it.
        private bool Step(float dt, Vector3 wish, ref bool jump)
        {
            Vector3 position = transform.position;
            bool landedOnPitFloor = false;

            Vector3 move = wish * (MoveSpeed * dt);
            if (move.sqrMagnitude > 0f)
            {
                if (CanMove(position, move))
                {
                    position += move;
                }
                else if (move.x != 0f && CanMove(position, new Vector3(move.x, 0f, 0f)))
                {
                    position.x += move.x;
                }
                else if (move.z != 0f && CanMove(position, new Vector3(0f, 0f, move.z)))
                {
                    position.z += move.z;
                }
            }

            if (grounded)
            {
                if (jump)
                {
                    jump = false;
                    grounded = false;
                    verticalVelocity = JumpSpeed;
                }
                else if (Physics.Raycast(position + Vector3.up * StepHeight, Vector3.down, out RaycastHit under,
                             StepHeight + GroundSnap, ~0, QueryTriggerInteraction.Ignore))
                {
                    // Keep the exact height while the ground is where the feet already are.
                    if (Mathf.Abs(under.point.y - position.y) > KeepHeightWithin)
                    {
                        position.y = under.point.y;
                    }
                }
                else
                {
                    grounded = false;
                    verticalVelocity = 0f;
                }
            }

            if (!grounded)
            {
                verticalVelocity = Mathf.Max(verticalVelocity + Gravity * dt, TerminalFallSpeed);
                float rise = verticalVelocity * dt;

                if (rise > 0f)
                {
                    if (Physics.Raycast(position + Vector3.up * HeadHeight, Vector3.up, rise + 0.2f, ~0,
                            QueryTriggerInteraction.Ignore))
                    {
                        verticalVelocity = 0f;
                    }
                    else
                    {
                        position.y += rise;
                    }
                }
                else if (Physics.Raycast(position + Vector3.up * 0.1f, Vector3.down, out RaycastHit landing,
                             0.1f - rise, ~0, QueryTriggerInteraction.Ignore))
                {
                    position.y = landing.point.y;
                    grounded = true;
                    verticalVelocity = 0f;
                    landedOnPitFloor = landing.collider.GetComponent<MissionPitFloor>() != null;
                }
                else
                {
                    position.y += rise;
                }
            }

            transform.position = position;
            return landedOnPitFloor;
        }

        // A move is allowed when nothing stands in the way at knee and head height and there is
        // ground somewhere below the destination: the level has no bottomless edges to walk off,
        // and the pits have floors.
        private static bool CanMove(Vector3 position, Vector3 move)
        {
            float distance = move.magnitude + WallProbe;
            Vector3 direction = move.normalized;

            if (Physics.Raycast(position + Vector3.up * StepHeight, direction, distance, ~0, QueryTriggerInteraction.Ignore)
                || Physics.Raycast(position + Vector3.up * HeadHeight, direction, distance, ~0, QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            return Physics.Raycast(position + move + Vector3.up * StepHeight, Vector3.down, 500f, ~0,
                QueryTriggerInteraction.Ignore);
        }

        private bool InPitVolume(Vector3 position)
        {
            foreach (MissionPitVolume pit in pits)
            {
                if (pit != null && pit.Contains(position))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
