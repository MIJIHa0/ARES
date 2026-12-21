#nullable disable

using System;
using System.Collections.Generic;
using EpochOfWar.Core;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace EpochOfWar.Combat.AgincourtV2
{
    /// <summary>
    /// Agincourt V2 VFX, CC0 SFX, Ridge Longbow Volley & Puddle Lightning Director.
    /// - Spawns telegraphed falling bodkin arrows (DEC-005 damage == 1) when SignalBannermen fire `agincourt.volley_call`
    ///   and triggers AgincourtStakeGate.OnVolleyImpact() on nearby standing stake cover.
    /// - Spawns native 16-PPU lightning bolts + sky Light2D flash + thunder SFX on `agincourt.puddle_lightning`.
    /// - Activates the western Boss Arena lock wall at x=236 ONLY after Boss/Intro activates (zero pre-entry L17 block,
    ///   zero x=232..235.5 invincible Boss cheese!).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AgincourtV2EffectDirector : MonoBehaviour
    {
        private int volleyDamage;
        private sealed class ActiveVfx
        {
            public GameObject Root;
            public SpriteRenderer Renderer;
            public Light2D FlashLight;
            public Sprite[] Frames;
            public float Age;
            public float Duration;
            public float PeakIntensity;
        }

        private static readonly HostileProjectileRules RidgeVolleyArrowRules = new HostileProjectileRules
        {
            speed = 16.5f,
            gravity = 12.5f,
            maxLifetimeSeconds = 3.0f,
            impactRadius = 0.28f,
            impactFlashSeconds = 0.12f,
            launchOffset = 0f,
            launchHeightOffset = 0f,
            minAimDistance = 1f,
            animationFps = 14f
        };

        [SerializeField] private Sprite[] bodkinArrowFrames = Array.Empty<Sprite>();
        [SerializeField] private Sprite[] lightningBoltFrames = Array.Empty<Sprite>();
        [SerializeField] private Material unlitMaterial;
        [SerializeField] private BoxCollider2D bossArenaWestLock;
        [SerializeField] private AgincourtBossController bossController;
        [SerializeField] private BossIntroDirector bossIntroDirector;

        private readonly List<ActiveVfx> activeVfx = new List<ActiveVfx>(8);
        private HostileArrowProjectile[] volleyPool;
        private AudioSource audioSource;
        private AudioClip clipNavalHorn;
        private AudioClip clipBowRelease;
        private AudioClip clipRopeSnap;
        private AudioClip clipDrawbridgeDrop;
        private AudioClip clipBoulderImpact;
        private AudioClip clipShieldClang;
        private AudioClip clipWarCry;

        public int SpawnedLightningCount { get; private set; }
        public int SpawnedVolleyCount { get; private set; }

        public void Configure(Sprite[] arrowFrames, Sprite[] boltFrames, Material unlitMat,
            BoxCollider2D westLock = null, AgincourtBossController boss = null, BossIntroDirector intro = null)
        {
            bodkinArrowFrames = arrowFrames ?? Array.Empty<Sprite>();
            lightningBoltFrames = boltFrames ?? Array.Empty<Sprite>();
            unlitMaterial = unlitMat;
            bossArenaWestLock = westLock;
            bossController = boss;
            bossIntroDirector = intro;
            if (bossArenaWestLock)
                bossArenaWestLock.enabled = false;
        }

        private void Awake()
        {
            EnsureAudioSource();
            if (bossArenaWestLock)
                bossArenaWestLock.enabled = false;
        }

        private void OnEnable()
        {
            EncounterSignalBus.OnSignalPublished += HandleSignal;
            CombatEventBus.OnHeroRespawned += OnHeroRespawned;
        }

        private void OnDisable()
        {
            EncounterSignalBus.OnSignalPublished -= HandleSignal;
            CombatEventBus.OnHeroRespawned -= OnHeroRespawned;
        }

        private void OnDestroy()
        {
            for (int i = activeVfx.Count - 1; i >= 0; i--)
            {
                if (activeVfx[i].Root)
                {
                    if (Application.isPlaying) Destroy(activeVfx[i].Root);
                    else DestroyImmediate(activeVfx[i].Root);
                }
            }
            activeVfx.Clear();
            if (volleyPool != null)
            {
                for (int i = 0; i < volleyPool.Length; i++)
                {
                    if (volleyPool[i])
                    {
                        if (Application.isPlaying) Destroy(volleyPool[i].gameObject);
                        else DestroyImmediate(volleyPool[i].gameObject);
                    }
                }
                volleyPool = null;
            }
        }

        private void OnHeroRespawned(string checkpointId, Vector3 pos)
        {
            if (bossArenaWestLock)
                bossArenaWestLock.enabled = false;
        }

        private void Update()
        {
            StepEffects(Time.deltaTime);
            SyncBossArenaWestLock();
        }

        private void SyncBossArenaWestLock()
        {
            if (!bossArenaWestLock)
                return;
            bool lockActive = (bossIntroDirector && bossIntroDirector.IsPlaying) ||
                              (bossController && bossController.IsActive && bossController.IsAlive);
            if (bossArenaWestLock.enabled != lockActive)
                bossArenaWestLock.enabled = lockActive;
        }

        public void StepEffects(float dt)
        {
            if (dt <= 0f || activeVfx.Count == 0)
                return;

            for (int i = activeVfx.Count - 1; i >= 0; i--)
            {
                ActiveVfx fx = activeVfx[i];
                if (!fx.Root)
                {
                    activeVfx.RemoveAt(i);
                    continue;
                }
                fx.Age += dt;
                float t = fx.Age / Mathf.Max(0.05f, fx.Duration);
                if (t >= 1f)
                {
                    if (Application.isPlaying) Destroy(fx.Root);
                    else DestroyImmediate(fx.Root);
                    activeVfx.RemoveAt(i);
                    continue;
                }
                if (fx.Renderer && fx.Frames != null && fx.Frames.Length > 0)
                {
                    int idx = Mathf.Clamp(Mathf.FloorToInt(t * fx.Frames.Length), 0, fx.Frames.Length - 1);
                    if (fx.Frames[idx])
                        fx.Renderer.sprite = fx.Frames[idx];
                }
                if (fx.FlashLight)
                {
                    float lt = Mathf.Clamp01(fx.Age / 0.30f);
                    fx.FlashLight.intensity = fx.PeakIntensity * (1f - lt) * (1f - lt);
                }
            }
        }

        private void HandleSignal(EncounterSignal signal)
        {
            switch (signal.Kind)
            {
                case "agincourt.volley_start":
                    PlayClip(ref clipNavalHorn, "Audio/SFX/sfx_naval_horn", 0.45f, 1.15f);
                    break;

                case "agincourt.volley_call":
                    FireRidgeLongbowVolley(signal.Position);
                    PlayClip(ref clipBowRelease, "Audio/SFX/sfx_bow_release", 0.72f, 0.94f);
                    break;

                case "agincourt.volley_cancelled":
                    PlayClip(ref clipRopeSnap, "Audio/SFX/sfx_rope_snap", 0.70f, 1.05f);
                    break;

                case "agincourt.puddle_lightning":
                    SpawnLightningBolt(signal.Position);
                    PlayClip(ref clipBoulderImpact, "Audio/SFX/sfx_boulder_impact", 0.92f, 0.72f);
                    break;

                case "agincourt.puddle_crackling":
                    PlayClip(ref clipShieldClang, "Audio/SFX/sfx_shield_clang", 0.35f, 1.55f);
                    break;

                case "agincourt.stake_gate_down":
                    PlayClip(ref clipRopeSnap, "Audio/SFX/sfx_rope_snap", 0.75f, 0.95f);
                    PlayClip(ref clipDrawbridgeDrop, "Audio/SFX/sfx_drawbridge_drop", 0.80f, 0.96f);
                    break;

                case "agincourt.commander_horn_start":
                    PlayClip(ref clipNavalHorn, "Audio/SFX/sfx_naval_horn", 0.76f, 0.88f);
                    break;

                case "agincourt.commander_horn_broken":
                    PlayClip(ref clipShieldClang, "Audio/SFX/sfx_shield_clang", 0.78f, 0.90f);
                    break;

                case "agincourt.commander_dead":
                    PlayClip(ref clipWarCry, "Audio/SFX/sfx_gaul_warcry", 0.72f, 0.92f);
                    break;
            }
        }

        private void FireRidgeLongbowVolley(Vector2 targetPos)
        {
            SpawnedVolleyCount++;
            // Notify nearby standing StakeGate cover (activating the real cover-vs-bridge binary choice!)
            AgincourtStakeGate gate = FindAnyObjectByType<AgincourtStakeGate>();
            if (gate && gate.IsCoverActive && Mathf.Abs(gate.transform.position.x - targetPos.x) <= 14f)
                gate.OnVolleyImpact();

            if (!Application.isPlaying)
                return;

            if (volleyPool == null)
            {
                volleyPool = new HostileArrowProjectile[12];
                for (int i = 0; i < volleyPool.Length; i++)
                {
                    volleyPool[i] = HostileArrowProjectile.Create(null, null, gameObject.scene);
                    if (bodkinArrowFrames is { Length: > 0 })
                        volleyPool[i].ConfigureFrames(bodkinArrowFrames);
                    if (volleyPool[i].TryGetComponent(out SpriteRenderer sr))
                    {
                        sr.sortingLayerName = "PlayFront";
                        sr.sortingOrder = 12;
                    }
                }
            }

            float windMul = AgincourtWindDirector.ActiveDirector
                ? AgincourtWindDirector.ActiveDirector.Sample(targetPos.x, 9.5f).WestArrowSpeedMul
                : 1f;

            // 4-arrow falling diagonal salvo arriving from the eastern English ridge
            for (int a = 0; a < 4; a++)
            {
                HostileArrowProjectile arrow = AcquireArrow();
                if (!arrow) break;
                float spreadX = (a - 1.5f) * 1.85f;
                Vector3 origin = new Vector3(targetPos.x + 8.5f + spreadX * 0.5f, targetPos.y + 11.5f + a * 0.65f, 0f);
                Vector2 velocity = new Vector2(-9.2f * windMul, -11.5f);
                if (volleyDamage == 0)
                    volleyDamage = GameDataLoader.LoadAll().GetEnemy("enm_e2_ag_longbow_bearer").attackDamage;
                arrow.Launch(origin, velocity, gameObject, RidgeVolleyArrowRules, volleyDamage);
            }
        }

        private HostileArrowProjectile AcquireArrow()
        {
            if (volleyPool == null) return null;
            for (int i = 0; i < volleyPool.Length; i++)
            {
                if (volleyPool[i] && !volleyPool[i].IsActive)
                    return volleyPool[i];
            }
            return volleyPool.Length > 0 ? volleyPool[0] : null;
        }

        public void SpawnLightningBolt(Vector2 worldPos)
        {
            SpawnedLightningCount++;
            var go = new GameObject("AgincourtV2_LightningBolt");
            go.transform.position = new Vector3(
                Mathf.Round(worldPos.x * 16f) / 16f,
                Mathf.Round(worldPos.y * 16f) / 16f,
                0f);
            go.transform.localScale = Vector3.one;

            var sr = go.AddComponent<SpriteRenderer>();
            if (unlitMaterial)
                sr.sharedMaterial = unlitMaterial;
            sr.sortingLayerName = "PlayFront";
            sr.sortingOrder = 25;
            sr.color = new Color(0.86f, 0.96f, 1f, 1f);
            if (lightningBoltFrames != null && lightningBoltFrames.Length > 0)
                sr.sprite = lightningBoltFrames[0];

            Light2D light = null;
            if (Application.isPlaying)
            {
                var lightGo = new GameObject("LightningFlashLight");
                lightGo.transform.SetParent(go.transform, false);
                lightGo.transform.localPosition = new Vector3(0f, 3.5f, 0f);
                light = lightGo.AddComponent<Light2D>();
                light.lightType = Light2D.LightType.Point;
                light.color = new Color(0.75f, 0.90f, 1f);
                light.intensity = 7.2f;
                light.pointLightInnerRadius = 2.0f;
                light.pointLightOuterRadius = 14.0f;
                light.falloffIntensity = 0.45f;
            }

            activeVfx.Add(new ActiveVfx
            {
                Root = go,
                Renderer = sr,
                FlashLight = light,
                Frames = lightningBoltFrames,
                Age = 0f,
                Duration = 0.55f,
                PeakIntensity = 7.2f
            });
        }

        private void EnsureAudioSource()
        {
            if (audioSource)
                return;
            Transform existing = transform.Find("AgincourtV2Effects_Audio");
            GameObject host = existing ? existing.gameObject : new GameObject("AgincourtV2Effects_Audio");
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
