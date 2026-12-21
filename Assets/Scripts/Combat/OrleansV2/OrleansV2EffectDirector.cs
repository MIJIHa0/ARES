#nullable disable

using System;
using System.Collections.Generic;
using EpochOfWar.Core;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace EpochOfWar.Combat.OrleansV2
{
    /// <summary>
    /// Orléans V2 dedicated VFX + verified CC0 SFX bridge for PowderPorter detonations,
    /// fuse ignitions, and Boiling-Oil Gatehouse valve diversions.
    /// Listens to EncounterSignalBus so effects fire reliably without coupling enemy modules to scene objects.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OrleansV2EffectDirector : MonoBehaviour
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

        [SerializeField] private Sprite[] powderBlastFrames = Array.Empty<Sprite>();
        [SerializeField] private Material unlitMaterial;

        private readonly List<ActiveBurst> activeBursts = new List<ActiveBurst>(8);
        private AudioSource audioSource;
        private AudioClip clipBoulderImpact;
        private AudioClip clipBrazierIgnite;
        private AudioClip clipAresEdict;
        private AudioClip clipShieldClang;
        private AudioClip clipDrawbridgeDrop;

        public int ActiveBurstCount => activeBursts.Count;
        public int SpawnedEffectCount { get; private set; }
        public Sprite[] PowderBlastFrames => powderBlastFrames;

        public void Configure(Sprite[] blastFrames, Material unlitMat)
        {
            powderBlastFrames = blastFrames ?? Array.Empty<Sprite>();
            unlitMaterial = unlitMat;
        }

        private void Awake()
        {
            EnsureAudioSource();
        }

        private void OnEnable()
        {
            EncounterSignalBus.OnSignalPublished += HandleSignal;
        }

        private void OnDisable()
        {
            EncounterSignalBus.OnSignalPublished -= HandleSignal;
        }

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

        private void Update()
        {
            StepEffects(Time.deltaTime);
        }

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

        public void ReceiveSignal(in EncounterSignal signal) => HandleSignal(signal);

        private void HandleSignal(EncounterSignal signal)
        {
            switch (signal.Kind)
            {
                case "orleans.fuse_ignite":
                    PlayClip(ref clipBrazierIgnite, "Audio/SFX/sfx_brazier_ignite", 0.52f, 1.18f);
                    break;

                case "orleans.explosion":
                    SpawnBurst(signal.Position, Color.white, 0.72f, 5.8f, new Color(1f, 0.62f, 0.22f));
                    PlayClip(ref clipBoulderImpact, "Audio/SFX/sfx_boulder_impact", 0.85f, 0.84f);
                    PlayClip(ref clipAresEdict, "Audio/SFX/sfx_skill_ares_edict", 0.48f, 0.88f);
                    break;

                case "orleans.oil_valve_divert":
                    PlayClip(ref clipShieldClang, "Audio/SFX/sfx_shield_clang", 0.65f, 0.92f);
                    PlayClip(ref clipDrawbridgeDrop, "Audio/SFX/sfx_drawbridge_drop", 0.58f, 1.08f);
                    if (signal.Payload == "gatehouse")
                    {
                        SpawnBurst(signal.Position, new Color(1f, 0.76f, 0.34f, 1f), 0.68f, 4.4f, new Color(1f, 0.52f, 0.14f));
                        PlayClip(ref clipBrazierIgnite, "Audio/SFX/sfx_brazier_ignite", 0.68f, 0.86f);
                    }
                    else if (signal.Payload == "arena_valve")
                    {
                        SpawnBurst(signal.Position, new Color(0.95f, 0.88f, 0.72f, 1f), 0.56f, 3.6f, new Color(1f, 0.72f, 0.34f));
                        PlayClip(ref clipBrazierIgnite, "Audio/SFX/sfx_brazier_ignite", 0.55f, 1.12f);
                    }
                    break;
            }
        }

        public void SpawnBurst(Vector2 worldPos, Color tint, float durationSec = 0.72f, float lightIntensity = 5.5f,
            Color? lightColor = null)
        {
            SpawnedEffectCount++;
            var go = new GameObject("OrleansV2_BlastBurst");
            go.transform.position = new Vector3(
                Mathf.Round(worldPos.x * 16f) / 16f,
                Mathf.Round(worldPos.y * 16f) / 16f,
                0f);
            go.transform.localScale = Vector3.one; // Strict native 1.0x 16-PPU zero-mixel!

            var sr = go.AddComponent<SpriteRenderer>();
            if (unlitMaterial)
                sr.sharedMaterial = unlitMaterial;
            sr.sortingLayerName = "PlayFront";
            sr.sortingOrder = 24;
            sr.color = tint;
            if (powderBlastFrames != null && powderBlastFrames.Length > 0)
                sr.sprite = powderBlastFrames[0];

            Light2D light = null;
            if (Application.isPlaying && lightIntensity > 0.1f)
            {
                var lightGo = new GameObject("BlastFlashLight");
                lightGo.transform.SetParent(go.transform, false);
                lightGo.transform.localPosition = new Vector3(0f, 1.1f, 0f);
                light = lightGo.AddComponent<Light2D>();
                light.lightType = Light2D.LightType.Point;
                light.color = lightColor ?? new Color(1f, 0.62f, 0.22f);
                light.intensity = lightIntensity;
                light.pointLightInnerRadius = 1.1f;
                light.pointLightOuterRadius = 7.5f;
                light.falloffIntensity = 0.52f;
            }

            activeBursts.Add(new ActiveBurst
            {
                Root = go,
                Renderer = sr,
                FlashLight = light,
                Frames = powderBlastFrames,
                Age = 0f,
                Duration = durationSec,
                PeakLightIntensity = lightIntensity
            });
        }

        private void EnsureAudioSource()
        {
            if (audioSource)
                return;
            // Dedicated child AudioSource prevents pitch stomping from OrleansDrownedBellTheater on the same host.
            Transform existing = transform.Find("OrleansV2Effects_Audio");
            GameObject host = existing ? existing.gameObject : new GameObject("OrleansV2Effects_Audio");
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
