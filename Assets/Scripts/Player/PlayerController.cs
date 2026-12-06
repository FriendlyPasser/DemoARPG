using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

namespace DemoARPG
{
    /// <summary>
    /// Path of Exile style character control: WASD to move, cursor to aim, attacks with
    /// wind-up / hit / recovery phases, input buffering and animation cancelling.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public class PlayerController : MonoBehaviour
    {
        /// <summary>A skill bound to an input, with its cooldown and combo position.</summary>
        [System.Serializable]
        public class SkillSlot
        {
            public string keyLabel;
            public SkillDefinition skill;
            [System.NonSerialized] public float readyAt;
            [System.NonSerialized] public int nextAction;
            public float CooldownLeft => Mathf.Max(0f, readyAt - Time.time);
        }

        public struct InputFrame
        {
            public Vector3 aimPoint;
            /// <summary>Keyboard move direction on the ground plane, zero when no key is held.</summary>
            public Vector3 moveDir;
            /// <summary>Bit i is set while the input of `slots[i]` is held.</summary>
            public int skills;
            public bool dodgeDown;
        }

        /// <summary>When set, replaces device input (used by the scripted playtest).</summary>
        public System.Func<InputFrame> InputOverride;

        enum State { Locomotion, Attack, Dodge }

        [Header("Movement")]
        public float moveSpeed = 5.2f;
        public float acceleration = 60f;
        public float deceleration = 80f;
        [Tooltip("Turn rate towards the cursor.")]
        public float turnSpeed = 540f;
        [Tooltip("Ground speed at which the run clip plays without foot sliding.")]
        public float runClipSpeed = 4f;
        public float bodyRadius = 0.35f;

        [Header("Combat")]
        public float attackSpeed = 1.25f;
        public float inputBufferTime = 0.25f;
        [Tooltip("Left click, right click, Q, E, R, F.")]
        public SkillSlot[] slots = new SkillSlot[0];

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
        [Tooltip("Skill weapon effects are attached here.")]
        public Transform weaponSocket;

        public float DodgeCooldownLeft => Mathf.Max(0f, dodgeReadyAt - Time.time);

        static readonly int MoveXId = Animator.StringToHash("MoveX");
        static readonly int MoveZId = Animator.StringToHash("MoveZ");
        static readonly int MoveAnimSpeedId = Animator.StringToHash("MoveAnimSpeed");
        static readonly int ActionSpeedId = Animator.StringToHash("ActionSpeed");

        NavMeshAgent agent;
        Camera cam;
        State state;
        Vector3 velocity;
        Vector3 keyMove;

        SkillSlot bufferedSkill;
        float bufferedSkillTime = -10f;
        bool bufferedSkillTapped;
        int prevSkills;
        float bufferedDodgeTime = -10f;
        Vector3 bufferedDodgeDir;

        SkillSlot activeSlot;
        float actionTime;
        BaseAction action;
        WeaponEffect weaponEffect;
        Vector3 aimTarget;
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
            keyMove = Flat(f.moveDir);
            if (keyMove.sqrMagnitude > 1f) keyMove.Normalize();
            if (keyMove.sqrMagnitude <= 0.01f) keyMove = Vector3.zero;

            for (int i = 0; i < slots.Length; i++)
                if ((f.skills & (1 << i)) != 0) Buffer(slots[i], (prevSkills & (1 << i)) == 0);
            prevSkills = f.skills;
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
                // A cursor over an enemy's body aims at that enemy, not at the ground seen behind it.
                if (Physics.Raycast(ray, out var hit, 200f))
                {
                    var d = hit.collider.GetComponentInParent<Damageable>();
                    if (d != null && d.IsAlive) f.aimPoint = d.transform.position;
                }
                if (mouse.leftButton.isPressed) f.skills |= 1;
                if (mouse.rightButton.isPressed) f.skills |= 2;
            }
            if (kb != null)
            {
                if (kb.qKey.isPressed) f.skills |= 4;
                if (kb.eKey.isPressed) f.skills |= 8;
                if (kb.rKey.isPressed) f.skills |= 16;
                if (kb.fKey.isPressed) f.skills |= 32;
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

        void Buffer(SkillSlot slot, bool tapped)
        {
            var skill = slot.skill;
            if (skill == null || skill.actions == null || skill.actions.Length == 0 || Time.time < slot.readyAt) return;
            // A held input must not replace a skill that was tapped and is still waiting to come out.
            if (!tapped && bufferedSkillTapped && bufferedSkill != null && bufferedSkill != slot
                && Time.time - bufferedSkillTime <= inputBufferTime) return;
            bufferedSkillTapped = tapped || (bufferedSkillTapped && bufferedSkill == slot);
            bufferedSkill = slot;
            bufferedSkillTime = Time.time;
        }

        bool ConsumeBufferedSkill(out SkillSlot slot)
        {
            slot = bufferedSkill;
            if (slot == null || Time.time - bufferedSkillTime > inputBufferTime || Time.time < slot.readyAt) return false;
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

        void TickLocomotion(float dt)
        {
            if (ConsumeBufferedDodge()) { StartDodge(); return; }
            if (ConsumeBufferedSkill(out var skill)) { StartAttack(skill, Flat(aimPoint - transform.position)); return; }

            Vector3 desired = keyMove * moveSpeed;

            float rate = desired.sqrMagnitude >= velocity.sqrMagnitude ? acceleration : deceleration;
            velocity = Vector3.MoveTowards(velocity, desired, rate * dt);
            if (velocity.sqrMagnitude > 1e-6f) agent.Move(velocity * dt);
            // Keys move, the cursor aims: the body turns to the cursor and strafes.
            Vector3 aim = Flat(aimPoint - transform.position);
            if (aim.sqrMagnitude > 0.09f) Face(aim, turnSpeed, dt);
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

        void StartAttack(SkillSlot slot, Vector3 dir)
        {
            var skill = slot.skill;
            state = State.Attack;
            activeSlot = slot;
            slot.readyAt = Time.time + skill.cooldown;
            hitDone = false;
            actionTime = 0f;
            aimDir = dir.sqrMagnitude > 1e-4f ? dir.normalized : transform.forward;
            aimTarget = aimPoint;
            lungeLeft = skill.lunge;

            // The skill only picks which base action to play; the motion and its timing belong to the action.
            action = skill.actions[slot.nextAction % skill.actions.Length];
            slot.nextAction = (slot.nextAction + 1) % skill.actions.Length;
            if (weaponTrail != null)
            {
                weaponTrail.startColor = new Color(skill.trailColor.r, skill.trailColor.g, skill.trailColor.b, skill.trailColor.a * 0.35f);
                weaponTrail.endColor = new Color(skill.trailColor.r, skill.trailColor.g, skill.trailColor.b, 0f);
            }
            StopWeaponEffect();
            if (skill.weaponEffect != null && weaponSocket != null)
            {
                var fx = Instantiate(skill.weaponEffect, weaponSocket);
                weaponEffect = fx.GetComponent<WeaponEffect>();
                if (weaponEffect == null) weaponEffect = fx.AddComponent<WeaponEffect>();
            }
            animator.SetFloat(ActionSpeedId, attackSpeed);
            animator.CrossFadeInFixedTime(action.StateName, 0.07f, 0, 0f);
        }

        void TickAttack(float dt)
        {
            var skill = activeSlot.skill;
            float prev = actionTime;
            actionTime += dt * attackSpeed;
            float t = actionTime;

            velocity = Vector3.MoveTowards(velocity, Vector3.zero, deceleration * dt);

            if (t < action.hitTime)
            {
                Face(aimDir, 1440f, dt);
                if (lungeLeft > 0f)
                {
                    // Ease the step in over the wind-up so the body weight follows the swing.
                    float step = Mathf.Min(lungeLeft, skill.lunge * (t - prev) / Mathf.Max(0.01f, action.hitTime));
                    if (!BlockedByEnemy(aimDir, step)) agent.Move(aimDir * step);
                    lungeLeft -= step;
                }
            }

            if (weaponTrail != null)
            {
                bool swinging = action.weaponTrail && t > action.hitTime - 0.14f && t < action.hitTime + 0.1f;
                if (swinging && !weaponTrail.emitting) weaponTrail.Clear();
                weaponTrail.emitting = swinging;
            }

            if (!hitDone && t >= action.hitTime)
            {
                hitDone = true;
                DealDamage(skill);
            }

            if (t >= action.cancelTime)
            {
                if (ConsumeBufferedDodge()) { EndAttack(); StartDodge(); return; }
                if (ConsumeBufferedSkill(out var next)) { StartAttack(next, Flat(aimPoint - transform.position)); return; }
                if (keyMove != Vector3.zero) { EndAttack(); ToLocomotion(0.12f); return; }
            }

            if (t >= action.endTime) { EndAttack(); ToLocomotion(0.22f); }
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

        void DealDamage(SkillDefinition s)
        {
            bool atAim = s.shape == HitShape.CircleAtAim;
            Vector3 centre = transform.position;
            if (atAim) centre += Vector3.ClampMagnitude(Flat(aimTarget - transform.position), s.range);
            float reach = atAim ? s.radius : s.range;

            bool any = false;
            foreach (var d in Damageable.All)
            {
                if (!d.IsAlive) continue;
                Vector3 to = Flat(d.transform.position - centre);
                float dist = to.magnitude;
                if (dist > reach + d.radius) continue;
                if (!atAim && s.arc < 360f && dist > 0.01f && Vector3.Angle(transform.forward, to) > s.arc * 0.5f) continue;
                Vector3 pushDir = dist > 0.01f ? to / dist : transform.forward;
                d.TakeHit(s.damage * Random.Range(0.85f, 1.15f), pushDir, s.knockback);
                any = true;
            }

            if (s.hitEffect != null)
            {
                // Sector skills land in front of the body, full circles around it.
                Vector3 at = atAim || s.arc >= 360f ? centre : centre + transform.forward * s.range * 0.6f;
                Destroy(Instantiate(s.hitEffect, at, transform.rotation), 3f);
            }
            if (any)
            {
                hitStopLeft = s.hitStop;
                if (IsoCamera.Instance != null) IsoCamera.Instance.Shake(s.shake);
            }
        }

        void EndAttack()
        {
            activeSlot = null;
            if (weaponTrail != null) weaponTrail.emitting = false;
            StopWeaponEffect();
        }

        void StopWeaponEffect()
        {
            if (weaponEffect != null) weaponEffect.Stop();
            weaponEffect = null;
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
                if (keyMove == Vector3.zero) velocity = dodgeDir * moveSpeed * 0.5f;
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
