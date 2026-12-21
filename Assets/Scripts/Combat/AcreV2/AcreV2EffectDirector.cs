#nullable disable

using System;
using System.Collections.Generic;
using EpochOfWar.Core;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace EpochOfWar.Combat.AcreV2
{
    /// <summary>
    /// Acre V2 dedicated VFX + verified CC0 SFX bridge for Greek-fire barrel blasts,
    /// siphon tank ruptures, hanging fire-cage impacts, slam drawbridge drops, sea-fire wall ignition,
    /// charred plank snaps, and heat-plume updrafts.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AcreV2EffectDirector : MonoBehaviour
    {
        private sealed class ActiveBurst
        {
            public GameObject Root;
            public SpriteRenderer Renderer;
            public Light2D FlashLight;
            public Sprite[] Frames;
            public float Age;
            public float Duration;
            public float PeakLightIntensity;
        }

        [SerializeField] private Sprite[] blastFrames = Array.Empty<Sprite>();
        [SerializeField] private Material unlitMaterial;

        private readonly List<ActiveBurst> activeBursts = new List<ActiveBurst>(8);
        private AudioSource audioSource;
        private AudioClip clipBoulderImpact;
        private AudioClip clipBrazierIgnite;
        private AudioClip clipRopeSnap;
        private AudioClip clipDrawbridgeDrop;
        private AudioClip clipShieldClang;
        private AudioClip clipAresEdict;

        public int SpawnedEffectCount { get; private set; }
        public int ActiveBurstCount => activeBursts.Count;

        public void Configure(Sprite[] frames, Material unlitMat)
        {
            blastFrames = frames ?? Array.Empty<Sprite>();
            unlitMaterial = unlitMat;
        }

        private void Awake() => EnsureAudioSource();

        private void OnEnable() => EncounterSignalBus.OnSignalPublished += HandleSignal;

        private void OnDisable() => EncounterSignalBus.OnSignalPublished -= HandleSignal;

        private void OnDestroy()
        {
            for (int i = activeBursts.Count - 1; i >= 0; i--)
            {
                if (activeBursts[i].Root)
                {
                    if (Application.isPlaying) Destroy(activeBursts[i].Root);
                    else DestroyImmediate(activeBursts[i].Root);
                }
            }
            activeBursts.Clear();
        }

        private void Update() => StepEffects(Time.deltaTime);

        public void StepEffects(float dt)
        {
            if (dt <= 0f || activeBursts.Count == 0)
                return;

            for (int i = activeBursts.Count - 1; i >= 0; i--)
            {
                ActiveBurst b = activeBursts[i];
                if (!b.Root)
                {
                    activeBursts.RemoveAt(i);
                    continue;
                }

                b.Age += dt;
                float t = b.Age / Mathf.Max(0.05f, b.Duration);
                if (t >= 1f)
                {
                    if (Application.isPlaying) Destroy(b.Root);
                    else DestroyImmediate(b.Root);
                    activeBursts.RemoveAt(i);
                    continue;
                }

                if (b.Renderer && b.Frames != null && b.Frames.Length > 0)
                {
                    int idx = Mathf.Clamp(Mathf.FloorToInt(t * b.Frames.Length), 0, b.Frames.Length - 1);
                    if (b.Frames[idx])
                        b.Renderer.sprite = b.Frames[idx];
                }

                if (b.FlashLight)
                {
                    float lightT = Mathf.Clamp01(b.Age / 0.36f);
                    b.FlashLight.intensity = b.PeakLightIntensity * (1f - lightT) * (1f - lightT);
                }
            }
        }

        private void HandleSignal(EncounterSignal signal)
        {
            switch (signal.Kind)
            {
                case "acre.barrel_blast":
                case "acre.siphon_burst":
                    SpawnBurst(signal.Position, new Color(1f, 0.84f, 0.42f, 1f), 0.72f, 5.6f, new Color(1f, 0.56f, 0.18f));
                    PlayClip(ref clipBoulderImpact, "Audio/SFX/sfx_boulder_impact", 0.82f, 0.88f);
                    PlayClip(ref clipBrazierIgnite, "Audio/SFX/sfx_brazier_ignite", 0.72f, 0.92f);
                    break;

                case "acre.cage_impact":
                    SpawnBurst(signal.Position, new Color(1f, 0.72f, 0.32f, 1f), 0.64f, 4.8f, new Color(1f, 0.48f, 0.14f));
                    PlayClip(ref clipShieldClang, "Audio/SFX/sfx_shield_clang", 0.76f, 0.74f);
                    PlayClip(ref clipBoulderImpact, "Audio/SFX/sfx_boulder_impact", 0.72f, 0.92f);
                    break;

                case "acre.drawbridge_latch":
                    PlayClip(ref clipRopeSnap, "Audio/SFX/sfx_rope_snap", 0.78f, 0.96f);
                    break;

                case "acre.drawbridge_down":
                    PlayClip(ref clipDrawbridgeDrop, "Audio/SFX/sfx_drawbridge_drop", 0.85f, 0.94f);
                    PlayClip(ref clipBoulderImpact, "Audio/SFX/sfx_boulder_impact", 0.60f, 0.85f);
                    break;

                case "acre.seafire_started":
                    SpawnBurst(signal.Position, new Color(0.68f, 1f, 0.52f, 1f), 0.80f, 5.8f, new Color(0.54f, 0.95f, 0.36f));
                    PlayClip(ref clipBrazierIgnite, "Audio/SFX/sfx_brazier_ignite", 0.85f, 0.78f);
                    PlayClip(ref clipAresEdict, "Audio/SFX/sfx_skill_ares_edict", 0.48f, 0.92f);
                    break;

                case "acre.warden_final_window":
                    SpawnBurst(signal.Position + new Vector2(0f, 1.4f), new Color(1f, 0.66f, 0.24f, 1f), 0.65f, 5.0f, new Color(1f, 0.44f, 0.14f));
                    PlayClip(ref clipShieldClang, "Audio/SFX/sfx_shield_clang", 0.75f, 0.82f);
                    break;

                case "acre.heat_plume":
                    PlayClip(ref clipBrazierIgnite, "Audio/SFX/sfx_brazier_ignite", 0.42f, 1.32f);
                    break;

                case "acre.plank_snap":
                    PlayClip(ref clipRopeSnap, "Audio/SFX/sfx_rope_snap", 0.62f, 0.82f);
                    break;
            }
        }

        public void SpawnBurst(Vector2 worldPos, Color tint, float durationSec = 0.70f, float lightIntensity = 5.0f,
            Color? lightColor = null)
        {
            SpawnedEffectCount++;
            var go = new GameObject("AcreV2_GreekFireBurst");
            go.transform.position = new Vector3(
                Mathf.Round(worldPos.x * 16f) / 16f,
                Mathf.Round(worldPos.y * 16f) / 16f,
                0f);
            go.transform.localScale = Vector3.one;

            var sr = go.AddComponent<SpriteRenderer>();
            if (unlitMaterial)
                sr.sharedMaterial = unlitMaterial;
            sr.sortingLayerName = "PlayFront";
            sr.sortingOrder = 24;
            sr.color = tint;
            if (blastFrames != null && blastFrames.Length > 0)
                sr.sprite = blastFrames[0];

            Light2D light = null;
            if (Application.isPlaying && lightIntensity > 0.1f)
            {
                var lightGo = new GameObject("AcreBlastLight");
                lightGo.transform.SetParent(go.transform, false);
                lightGo.transform.localPosition = new Vector3(0f, 1.0f, 0f);
                light = lightGo.AddComponent<Light2D>();
                light.lightType = Light2D.LightType.Point;
                light.color = lightColor ?? new Color(1f, 0.58f, 0.18f);
                light.intensity = lightIntensity;
                light.pointLightInnerRadius = 1.0f;
                light.pointLightOuterRadius = 7.2f;
                light.falloffIntensity = 0.52f;
            }

            activeBursts.Add(new ActiveBurst
            {
                Root = go,
                Renderer = sr,
                FlashLight = light,
                Frames = blastFrames,
                Age = 0f,
                Duration = durationSec,
                PeakLightIntensity = lightIntensity
            });
        }

        private void EnsureAudioSource()
        {
            if (audioSource)
                return;
            Transform existing = transform.Find("AcreV2Effects_Audio");
            GameObject host = existing ? existing.gameObject : new GameObject("AcreV2Effects_Audio");
            if (!existing)
                host.transform.SetParent(transform, false);
            if(!host.TryGetComponent(out audioSource))audioSource=host.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f;
        }

        private void PlayClip(ref AudioClip cache, string resourcePath, float volume, float pitch)
        {
            if (!Application.isPlaying)
                return;
            EnsureAudioSource();
            if (!cache)
                cache = Resources.Load<AudioClip>(resourcePath);
            if (!cache || !audioSource)
                return;
            audioSource.pitch = pitch;
            audioSource.PlayOneShot(cache, volume);
        }
    }
}
