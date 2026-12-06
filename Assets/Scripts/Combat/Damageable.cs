using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DemoARPG
{
    /// <summary>Training target: reacts to hits with flinch, knockback, flash and respawns after death.</summary>
    public class Damageable : MonoBehaviour
    {
        public static readonly List<Damageable> All = new List<Damageable>();

        public float maxHealth = 120f;
        public float radius = 0.4f;
        public float respawnDelay = 4f;
        public Animator animator;
        public Color baseColor = Color.white;
        public Color flashColor = new Color(1f, 0.35f, 0.3f);

        public bool IsAlive { get; private set; } = true;
        public float Health { get; private set; }

        Renderer[] renderers;
        MaterialPropertyBlock block;
        Collider[] colliders;
        Vector3 spawnPos, knockVel;
        Quaternion spawnRot;
        float flash;
        bool hitToggle;
        static readonly int ColorId = Shader.PropertyToID("_Color");

        void Awake()
        {
            Health = maxHealth;
            spawnPos = transform.position;
            spawnRot = transform.rotation;
            renderers = GetComponentsInChildren<Renderer>();
            colliders = GetComponentsInChildren<Collider>();
            block = new MaterialPropertyBlock();
            if (animator == null) animator = GetComponentInChildren<Animator>();
            block.SetColor(ColorId, baseColor);
            foreach (var r in renderers) r.SetPropertyBlock(block);
        }

        void OnEnable() { All.Add(this); }
        void OnDisable() { All.Remove(this); }

        public void TakeHit(float damage, Vector3 dir, float knockback)
        {
            if (!IsAlive) return;
            Health -= damage;
            flash = 1f;
            knockVel = dir * knockback * 3f;
            FloatingText.Spawn(transform.position + Vector3.up * 2.1f, Mathf.RoundToInt(damage).ToString());

            if (Health <= 0f)
            {
                IsAlive = false;
                foreach (var c in colliders) c.enabled = false;
                if (animator != null) animator.CrossFadeInFixedTime("Death_A", 0.08f, 0, 0f);
                StartCoroutine(Respawn());
            }
            else if (animator != null)
            {
                hitToggle = !hitToggle;
                animator.CrossFadeInFixedTime(hitToggle ? "Hit_A" : "Hit_B", 0.05f, 0, 0f);
                if (dir.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(-dir, Vector3.up);
            }
        }

        IEnumerator Respawn()
        {
            yield return new WaitForSeconds(respawnDelay);
            transform.SetPositionAndRotation(spawnPos, spawnRot);
            knockVel = Vector3.zero;
            Health = maxHealth;
            IsAlive = true;
            foreach (var c in colliders) c.enabled = true;
            if (animator != null) animator.CrossFadeInFixedTime("Idle", 0.1f, 0, 0f);
        }

        void Update()
        {
            if (knockVel.sqrMagnitude > 0.0001f)
            {
                transform.position += knockVel * Time.deltaTime;
                knockVel = Vector3.Lerp(knockVel, Vector3.zero, 1f - Mathf.Exp(-12f * Time.deltaTime));
            }

            if (flash > 0f || block.isEmpty == false)
            {
                flash = Mathf.Max(0f, flash - Time.deltaTime * 6f);
                block.SetColor(ColorId, Color.Lerp(baseColor, flashColor, flash));
                foreach (var r in renderers) r.SetPropertyBlock(block);
            }
        }
    }
}
