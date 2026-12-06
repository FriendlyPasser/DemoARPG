using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

namespace DemoARPG
{
    /// <summary>
    /// Path of Exile style character control: click/hold to move, attacks with
    /// wind-up / hit / recovery phases, input buffering and animation cancelling.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public class PlayerController : MonoBehaviour
    {
        [System.Serializable]
        public class Skill
        {
            public string name;
            public Swing[] swings;
            public float range = 2.4f;
            public float arc = 120f;
            public float damage = 20f;
            public float knockback = 2f;
            public float lunge = 0.5f;
            public float hitStop = 0.05f;
            public float shake = 0.12f;
            public float cooldown;
            [System.NonSerialized] public float readyAt;
            [System.NonSerialized] public int nextAnim;
        }

        /// <summary>One animation of a skill. Times are seconds of animation at attack speed 1.</summary>
        [System.Serializable]
        public struct Swing
        {
            public string state;
            public float hitTime, cancelTime, endTime;
            public Swing(string state, float hitTime, float cancelTime, float endTime)
            {
                this.state = state; this.hitTime = hitTime; this.cancelTime = cancelTime; this.endTime = endTime;
            }
        }

        public struct InputFrame
        {
            public Vector3 aimPoint;
            /// <summary>Keyboard move direction on the ground plane, zero when no key is held.</summary>
            public Vector3 moveDir;
            public Damageable hover;
            public bool moveHeld, moveDown, standStill, heavy, spin, dodgeDown;
        }

        /// <summary>When set, replaces device input (used by the scripted playtest).</summary>
        public System.Func<InputFrame> InputOverride;

        enum State { Locomotion, Attack, Dodge }

        [Header("Movement")]
        public float moveSpeed = 5.2f;
        public float acceleration = 60f;
        public float deceleration = 80f;
        public float turnSpeed = 1080f;
        [Tooltip("Turn rate towards the cursor while moving with the keys.")]
        public float aimTurnSpeed = 540f;
        public float stopDistance = 0.12f;
        [Tooltip("Ground speed at which the run clip plays without foot sliding.")]
        public float runClipSpeed = 4f;
        public float bodyRadius = 0.35f;

        [Header("Combat")]
        public float attackSpeed = 1.25f;
        public float inputBufferTime = 0.25f;
        public Skill basicAttack = new Skill
        {
            name = "Attack",
            swings = new[]
            {
                new Swing("Sword_Regular_A", 0.25f, 0.5f, 0.95f),
                new Swing("Sword_Regular_B", 0.26f, 0.55f, 1f),
                new Swing("Sword_Regular_C", 0.69f, 0.95f, 1.4f),
            },
            range = 2.2f,
        };
        public Skill heavyAttack = new Skill
        {
            name = "Heavy Strike",
            swings = new[] { new Swing("Sword_Heavy_A", 0.49f, 0.8f, 1.3f), new Swing("Sword_Heavy_B", 0.36f, 0.7f, 1.1f) },
            damage = 45f, knockback = 5f, lunge = 1.2f, range = 2.5f, arc = 70f, hitStop = 0.09f, shake = 0.25f,
        };
        public Skill spinAttack = new Skill
        {
            name = "Cyclone Slash",
            swings = new[] { new Swing("Sword_Heavy_C", 0.52f, 0.85f, 1.2f), new Swing("Sword_Heavy_C_Alt", 0.52f, 0.85f, 1.2f) },
            damage = 30f, knockback = 3.5f, lunge = 0f, range = 2.7f, arc = 360f, hitStop = 0.07f, shake = 0.2f, cooldown = 1.5f,
        };

        [Header("Dodge")]
        public string dodgeState = "Roll";
        [Tooltip("Seconds of the dodge clip that are played over the dodge.")]
        public float dodgeClipTime = 1.05f;
        public float dodgeDistance = 4.5f;
        public float dodgeDuration = 0.55f;
        public float dodgeCooldown = 0.7f;

        [Header("References")]
        public Animator animator;
        public TrailRenderer weaponTrail;
        public ClickMarker clickMarker;

        public Damageable HoverTarget { get; private set; }
        public float DodgeCooldownLeft => Mathf.Max(0f, dodgeReadyAt - Time.time);
        public float SpinCooldownLeft => Mathf.Max(0f, spinAttack.readyAt - Time.time);

        static readonly int MoveXId = Animator.StringToHash("MoveX");
        static readonly int MoveZId = Animator.StringToHash("MoveZ");
        static readonly int MoveAnimSpeedId = Animator.StringToHash("MoveAnimSpeed");
        static readonly int ActionSpeedId = Animator.StringToHash("ActionSpeed");

        NavMeshAgent agent;
        Camera cam;
        readonly Vector3[] corners = new Vector3[32];
        NavMeshPath path;
        int cornerCount, cornerIndex;
        bool hasPath;

        State state;
        Vector3 velocity;
        Damageable target;
        bool targetAttackStarted;
        bool moveHeld;
        Vector3 keyMove;

        Skill bufferedSkill;
        float bufferedSkillTime = -10f;
        float bufferedDodgeTime = -10f;
        Vector3 bufferedDodgeDir;

        Skill activeSkill;
        float actionTime;
        Swing swing;
        bool hitDone;
        Vector3 aimDir;
        float lungeLeft;
        float hitStopLeft;
        float dodgeReadyAt;
        Vector3 dodgeDir;
        Vector3 aimPoint;
        float smoothedSpeed;
        Vector3 smoothedLocalMove;

        void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            agent.updateRotation = false;
            agent.updateUpAxis = false;
            agent.radius = bodyRadius;
            path = new NavMeshPath();
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (weaponTrail != null) weaponTrail.emitting = false;
        }

        void Start()
        {
            cam = Camera.main;
            // The NavMesh is baked at runtime, so the agent is only enabled after it exists.
            if (NavMesh.SamplePosition(transform.position, out var hit, 5f, NavMesh.AllAreas))
                transform.position = hit.position;
            agent.enabled = true;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            ReadInput();

            if (hitStopLeft > 0f)
            {
                hitStopLeft -= Time.unscaledDeltaTime;
                animator.speed = hitStopLeft > 0f ? 0.03f : 1f;
                return;
            }

            switch (state)
            {
                case State.Locomotion: TickLocomotion(dt); break;
                case State.Attack: TickAttack(dt); break;
                case State.Dodge: TickDodge(dt); break;
            }

            ResolveEnemyOverlap();
            UpdateAnimator(dt);
        }

        // ---------------------------------------------------------------- input

        void ReadInput()
        {
            InputFrame f = InputOverride != null ? InputOverride() : ReadDevice();
            aimPoint = f.aimPoint;
            HoverTarget = f.hover;

            keyMove = Flat(f.moveDir);
            if (keyMove.sqrMagnitude > 1f) keyMove.Normalize();
            bool keyMoving = keyMove.sqrMagnitude > 0.01f;
            if (!keyMoving) keyMove = Vector3.zero;

            if (keyMoving)
            {
                // Keys steer, so the mouse button only attacks towards the cursor.
                target = null;
                hasPath = false;
                if (f.moveHeld) Buffer(basicAttack);
            }
            else if (f.moveHeld && f.standStill)
            {
                target = null;
                Buffer(basicAttack);
            }
            else if (f.moveDown)
            {
                if (HoverTarget != null)
                {
                    target = HoverTarget;
                    targetAttackStarted = false;
                }
                else
                {
                    target = null;
                    SetDestination(aimPoint);
                    if (clickMarker != null) clickMarker.Show(aimPoint);
                }
            }
            else if (f.moveHeld)
            {
                if (target == null || !target.IsAlive)
                {
                    target = null;
                    SetDestination(aimPoint);
                }
            }
            else if (target != null && targetAttackStarted)
            {
                target = null;
            }
            moveHeld = f.moveHeld || keyMoving;

            if (f.heavy) Buffer(heavyAttack);
            if (f.spin) Buffer(spinAttack);
            if (f.dodgeDown) { bufferedDodgeTime = Time.time; bufferedDodgeDir = keyMove; }
        }

        InputFrame ReadDevice()
        {
            var f = new InputFrame { aimPoint = transform.position };
            var mouse = Mouse.current;
            var kb = Keyboard.current;
            if (mouse != null && cam != null)
            {
                Ray ray = cam.ScreenPointToRay(mouse.position.ReadValue());
                var ground = new Plane(Vector3.up, new Vector3(0f, transform.position.y, 0f));
                if (ground.Raycast(ray, out float dist)) f.aimPoint = ray.GetPoint(dist);
                if (Physics.Raycast(ray, out var hit, 200f))
                {
                    var d = hit.collider.GetComponentInParent<Damageable>();
                    if (d != null && d.IsAlive) f.hover = d;
                }
                if (f.hover == null) f.hover = NearestEnemy(f.aimPoint, 0.9f);
                f.moveHeld = mouse.leftButton.isPressed;
                f.moveDown = mouse.leftButton.wasPressedThisFrame;
                f.heavy = mouse.rightButton.isPressed;
            }
            if (kb != null)
            {
                f.standStill = kb.shiftKey.isPressed;
                f.spin = kb.qKey.isPressed;
                f.dodgeDown = kb.spaceKey.wasPressedThisFrame;
                float x = (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f);
                float z = (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f);
                if ((x != 0f || z != 0f) && cam != null)
                {
                    // Screen-relative: W is up the screen, D is right.
                    Vector3 fwd = Flat(cam.transform.forward).normalized;
                    Vector3 right = Flat(cam.transform.right).normalized;
                    f.moveDir = (fwd * z + right * x).normalized;
                }
            }
            return f;
        }

        public static Damageable NearestEnemy(Vector3 point, float maxDist)
        {
            Damageable best = null;
            foreach (var d in Damageable.All)
            {
                if (!d.IsAlive) continue;
                float dist = Flat(d.transform.position - point).magnitude;
                if (dist < maxDist) { maxDist = dist; best = d; }
            }
            return best;
        }

        void Buffer(Skill skill)
        {
            if (Time.time < skill.readyAt) return;
            bufferedSkill = skill;
            bufferedSkillTime = Time.time;
        }

        bool ConsumeBufferedSkill(out Skill skill)
        {
            skill = bufferedSkill;
            if (skill == null || Time.time - bufferedSkillTime > inputBufferTime || Time.time < skill.readyAt) return false;
            bufferedSkill = null;
            return true;
        }

        bool ConsumeBufferedDodge()
        {
            if (Time.time - bufferedDodgeTime > inputBufferTime || Time.time < dodgeReadyAt) return false;
            bufferedDodgeTime = -10f;
            return true;
        }

        // ------------------------------------------------------------- movement

        void SetDestination(Vector3 point)
        {
            if (!agent.enabled) return;
            if (NavMesh.SamplePosition(point, out var hit, 100f, NavMesh.AllAreas)) point = hit.position;
            if (Flat(point - transform.position).magnitude < stopDistance) { hasPath = false; return; }

            if (NavMesh.CalculatePath(transform.position, point, NavMesh.AllAreas, path) && path.status != NavMeshPathStatus.PathInvalid)
            {
                cornerCount = path.GetCornersNonAlloc(corners);
                cornerIndex = 1;
                hasPath = cornerCount > 1;
            }
            else
            {
                hasPath = false;
            }
        }

        float RemainingDistance()
        {
            float d = Flat(corners[cornerIndex] - transform.position).magnitude;
            for (int i = cornerIndex; i < cornerCount - 1; i++) d += Flat(corners[i + 1] - corners[i]).magnitude;
            return d;
        }

        void TickLocomotion(float dt)
        {
            if (ConsumeBufferedDodge()) { StartDodge(); return; }
            if (ConsumeBufferedSkill(out var skill)) { StartAttack(skill, Flat(aimPoint - transform.position), skill != basicAttack); return; }

            if (target != null && target.IsAlive)
            {
                Vector3 toTarget = Flat(target.transform.position - transform.position);
                float reach = basicAttack.range * 0.8f + target.radius;
                if (toTarget.magnitude <= reach)
                {
                    targetAttackStarted = true;
                    StartAttack(basicAttack, toTarget);
                    return;
                }
                SetDestination(target.transform.position);
            }

            Vector3 desired = Vector3.zero;
            if (keyMove != Vector3.zero)
            {
                desired = keyMove * moveSpeed;
            }
            else if (hasPath)
            {
                while (cornerIndex < cornerCount - 1 && Flat(corners[cornerIndex] - transform.position).magnitude < 0.25f) cornerIndex++;
                float remaining = RemainingDistance();
                if (remaining <= stopDistance)
                {
                    hasPath = false;
                }
                else
                {
                    // Brake so the character arrives without overshooting.
                    float speed = Mathf.Min(moveSpeed, Mathf.Sqrt(2f * deceleration * 0.5f * remaining) + 0.5f);
                    desired = Flat(corners[cornerIndex] - transform.position).normalized * speed;
                }
            }

            float rate = desired.sqrMagnitude >= velocity.sqrMagnitude ? acceleration : deceleration;
            velocity = Vector3.MoveTowards(velocity, desired, rate * dt);
            if (velocity.sqrMagnitude > 1e-6f) agent.Move(velocity * dt);
            if (keyMove != Vector3.zero)
            {
                // Keys move, the cursor aims: the body turns to the cursor and strafes.
                Vector3 aim = Flat(aimPoint - transform.position);
                if (aim.sqrMagnitude > 0.09f) Face(aim, aimTurnSpeed, dt);
            }
            else if (desired.sqrMagnitude > 0.01f) Face(desired, turnSpeed, dt);
        }

        void Face(Vector3 dir, float degPerSec, float dt)
        {
            dir = Flat(dir);
            if (dir.sqrMagnitude < 1e-6f) return;
            var want = Quaternion.LookRotation(dir, Vector3.up);
            // Turn faster for large angles so reversals stay snappy while small corrections stay smooth.
            float angle = Quaternion.Angle(transform.rotation, want);
            float step = (degPerSec + angle * 8f) * dt;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, want, step);
        }

        void ResolveEnemyOverlap()
        {
            if (!agent.enabled || state == State.Dodge) return;
            foreach (var d in Damageable.All)
            {
                if (!d.IsAlive) continue;
                Vector3 away = Flat(transform.position - d.transform.position);
                float min = bodyRadius + d.radius;
                float dist = away.magnitude;
                if (dist >= min) continue;
                Vector3 n = dist > 1e-4f ? away / dist : -transform.forward;
                agent.Move(n * (min - dist));
            }
        }

        // --------------------------------------------------------------- attack

        void StartAttack(Skill skill, Vector3 dir, bool lunge = true)
        {
            state = State.Attack;
            activeSkill = skill;
            skill.readyAt = Time.time + skill.cooldown;
            hasPath = false;
            hitDone = false;
            actionTime = 0f;
            aimDir = dir.sqrMagnitude > 1e-4f ? dir.normalized : transform.forward;
            lungeLeft = lunge ? skill.lunge : 0f;

            swing = skill.swings[skill.nextAnim];
            skill.nextAnim = (skill.nextAnim + 1) % skill.swings.Length;
            animator.SetFloat(ActionSpeedId, attackSpeed);
            animator.CrossFadeInFixedTime(swing.state, 0.07f, 0, 0f);
        }

        void TickAttack(float dt)
        {
            var s = activeSkill;
            float prev = actionTime;
            actionTime += dt * attackSpeed;
            float t = actionTime;

            velocity = Vector3.MoveTowards(velocity, Vector3.zero, deceleration * dt);

            if (t < swing.hitTime)
            {
                Face(aimDir, 1440f, dt);
                if (lungeLeft > 0f)
                {
                    // Ease the step in over the wind-up so the body weight follows the swing.
                    float step = Mathf.Min(lungeLeft, s.lunge * (t - prev) / Mathf.Max(0.01f, swing.hitTime));
                    if (!BlockedByEnemy(aimDir, step)) agent.Move(aimDir * step);
                    lungeLeft -= step;
                }
            }

            if (weaponTrail != null)
            {
                bool swinging = t > swing.hitTime - 0.14f && t < swing.hitTime + 0.1f;
                if (swinging && !weaponTrail.emitting) weaponTrail.Clear();
                weaponTrail.emitting = swinging;
            }

            if (!hitDone && t >= swing.hitTime)
            {
                hitDone = true;
                DealDamage(s);
            }

            if (t >= swing.cancelTime)
            {
                if (ConsumeBufferedDodge()) { EndAttack(); StartDodge(); return; }
                if (ConsumeBufferedSkill(out var next)) { StartAttack(next, Flat(aimPoint - transform.position), next != basicAttack); return; }
                if (target != null && target.IsAlive && Flat(target.transform.position - transform.position).magnitude <= basicAttack.range * 0.8f + target.radius)
                {
                    targetAttackStarted = true;
                    StartAttack(basicAttack, Flat(target.transform.position - transform.position));
                    return;
                }
                if (hasPath || keyMove != Vector3.zero || (target != null && target.IsAlive)) { EndAttack(); ToLocomotion(0.12f); return; }
            }

            if (t >= swing.endTime) { EndAttack(); ToLocomotion(0.22f); }
        }

        bool BlockedByEnemy(Vector3 dir, float step)
        {
            Vector3 next = transform.position + dir * step;
            foreach (var d in Damageable.All)
            {
                if (!d.IsAlive) continue;
                if (Flat(d.transform.position - next).magnitude < bodyRadius + d.radius + 0.35f) return true;
            }
            return false;
        }

        void DealDamage(Skill s)
        {
            bool any = false;
            foreach (var d in Damageable.All)
            {
                if (!d.IsAlive) continue;
                Vector3 to = Flat(d.transform.position - transform.position);
                float dist = to.magnitude;
                if (dist > s.range + d.radius) continue;
                if (s.arc < 360f && dist > 0.01f && Vector3.Angle(transform.forward, to) > s.arc * 0.5f) continue;
                Vector3 pushDir = dist > 0.01f ? to / dist : transform.forward;
                d.TakeHit(s.damage * Random.Range(0.85f, 1.15f), pushDir, s.knockback);
                any = true;
            }
            if (any)
            {
                hitStopLeft = s.hitStop;
                if (IsoCamera.Instance != null) IsoCamera.Instance.Shake(s.shake);
            }
        }

        void EndAttack()
        {
            activeSkill = null;
            if (weaponTrail != null) weaponTrail.emitting = false;
        }

        void ToLocomotion(float fade)
        {
            state = State.Locomotion;
            animator.CrossFadeInFixedTime("Locomotion", fade, 0);
        }

        // ---------------------------------------------------------------- dodge

        void StartDodge()
        {
            state = State.Dodge;
            dodgeReadyAt = Time.time + dodgeCooldown;
            // Roll the way the keys were held when the roll was pressed; without keys, towards the cursor.
            Vector3 dir = bufferedDodgeDir != Vector3.zero ? bufferedDodgeDir : Flat(aimPoint - transform.position);
            dodgeDir = dir.sqrMagnitude > 0.04f ? dir.normalized : transform.forward;
            transform.rotation = Quaternion.LookRotation(dodgeDir, Vector3.up);
            actionTime = 0f;
            hasPath = false;
            target = null;
            animator.SetFloat(ActionSpeedId, dodgeClipTime / dodgeDuration);
            animator.CrossFadeInFixedTime(dodgeState, 0.05f, 0, 0f);
        }

        void TickDodge(float dt)
        {
            actionTime += dt;
            float t = Mathf.Clamp01(actionTime / dodgeDuration);
            // Ease-out: fast burst that settles into run speed, so it chains into running.
            float peak = 2f * dodgeDistance / dodgeDuration - moveSpeed;
            float speed = Mathf.Lerp(peak, moveSpeed, t);
            velocity = dodgeDir * speed;
            agent.Move(velocity * dt);

            if (t >= 1f)
            {
                if (!moveHeld) velocity = dodgeDir * moveSpeed * 0.5f;
                ToLocomotion(0.15f);
            }
        }

        // ------------------------------------------------------------ animation

        void UpdateAnimator(float dt)
        {
            float speed = state == State.Locomotion ? velocity.magnitude : 0f;
            smoothedSpeed = Mathf.Lerp(smoothedSpeed, speed, 1f - Mathf.Exp(-18f * dt));
            Vector3 local = state == State.Locomotion ? transform.InverseTransformDirection(velocity) / moveSpeed : Vector3.zero;
            smoothedLocalMove = Vector3.Lerp(smoothedLocalMove, Vector3.ClampMagnitude(local, 1f), 1f - Mathf.Exp(-14f * dt));
            animator.SetFloat(MoveXId, smoothedLocalMove.x);
            animator.SetFloat(MoveZId, smoothedLocalMove.z);
            animator.SetFloat(MoveAnimSpeedId, Mathf.Lerp(1f, Mathf.Clamp(smoothedSpeed / runClipSpeed, 0.7f, 1.6f), Mathf.Clamp01(smoothedSpeed / moveSpeed * 2f)));
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
    }
}
