using System.Linq;
using EpochOfWar.Core;
using EpochOfWar.Player;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace EpochOfWar.Combat
{
    [DefaultExecutionOrder(20)]
    public sealed class SiegeProgress : MonoBehaviour
    {
        public bool port;
        public ShootableRopeDrawbridge[] spans;
        public SpriteRenderer ship, flag, sight;
        public Sprite[] sailing, raising, warning;
        public BoxCollider2D barricade;
        public SiegeLock mooringLock;
        public Vector3 mooring;
        public SpriteRenderer blast;
        public Sprite[] blastFrames;
        const int Breached = 8; // Bits 1 and 2 are bridges. Old saves used 4 for the automatic ship.
        float blastTime = -1f;
        int blastDamage;
        public bool CanLaunch => port && barricade && barricade.gameObject.activeSelf && crossing < 0;
        public SpriteRenderer exitBeaconRenderer;
        public Sprite[] exitBeaconLitFrames, muzzleChargeFrames, trenchDustFrames, dropLineFrames;
        public SpriteRenderer[] dropEffects;
        public Material cueMaterial;
        public SpriteRenderer[] chargeEffects;
        float chargeStart, chargeDuration, chargeDirection;
        readonly float[] drops = { -1f, -1f };

        internal void BeginCharge(float direction, float seconds, bool visible)
        {
            chargeStart = Time.time;
            chargeDuration = visible ? seconds : 0;
            chargeDirection = direction;
        }

        static Sprite Frame(Sprite[] frames, float fraction) =>
            frames[Mathf.Clamp((int)(fraction * frames.Length), 0, frames.Length - 1)];

        void UpdateEffects()
        {
            if (chargeEffects != null && hero && elite)
            {
                bool show = hero.IsAlive && elite.isActiveAndEnabled && elite.IsAlive &&
                    elite.SiegeStep > 0 && Time.time - chargeStart < chargeDuration;
                for (int i = 0; i < chargeEffects.Length; i++)
                {
                    var cue = chargeEffects[i];
                    if (!cue) continue;
                    cue.enabled = show;
                    if (!show) continue;
                    cue.sprite = Frame(port ? danger : muzzleChargeFrames, (Time.time - chargeStart) / chargeDuration);
                    cue.flipX = chargeDirection < 0;
                    float dx = port ? (i - 1) * cue.sprite.bounds.size.x : chargeDirection * 2;
                    cue.transform.position = elite.transform.position + new Vector3(dx, port ? 0 : .65f);
                }
            }
            if (port || dropEffects == null) return;
            for (int i = 0; i < dropEffects.Length; i++)
            {
                if (i >= drops.Length || drops[i] < 0) continue;
                float age = Time.time - drops[i];
                var cue = dropEffects[i];
                if (!cue) continue;
                cue.enabled = age < 1.6f;
                if (!cue.enabled) { drops[i] = -1; continue; }
                cue.sprite = age < .9f ? Frame(dropLineFrames, age / .9f)
                    : Frame(trenchDustFrames, (age - .9f) / .7f);
            }
        }

        RunStateService run;
        HeroVitalsAndFervor hero;
        EnemyUnitController[] units;
        Vector3[] homes;
        EnemyUnitController elite;
        Vector3 eliteHome;
        int batch, offset;
        float crossing = -1, victory = -1;
        bool dead, done, falling, eliteEngaged, warnedAboutSpans;
        Vector3 safe;
        bool started, interrupted, subscribed;
        int localFlags, fallCost = 1;
        public bool Active => started;
        public Sprite[] danger;

        bool EliteDown => (run != null && run.State != null && run.State.fieldEliteDown) ||
            (elite != null && !elite.IsAlive);

        bool FieldHas(int flag) => run != null ? run.FieldHas(flag) : (localFlags & flag) != 0;

        bool MarkField(int flag)
        {
            if (run != null) return run.MarkField(flag);
            if ((localFlags & flag) != 0) return false;
            localFlags |= flag;
            return true;
        }

        void OnEnable() => EnsureSubscribed();
        void OnDisable() => Unsubscribe();
        void OnDestroy() => Unsubscribe();

        void EnsureSubscribed()
        {
            if (subscribed) return;
            subscribed = true;
            CombatEventBus.OnHeroRespawned += HandleHeroRespawned;
        }

        void Unsubscribe()
        {
            if (!subscribed) return;
            subscribed = false;
            CombatEventBus.OnHeroRespawned -= HandleHeroRespawned;
        }

        void HandleHeroRespawned(string checkpointId, Vector3 position)
        {
            if (!this || !Active) return;
            ResetForRespawn();
        }

        public bool BreakGun()
        {
            if (interrupted) return false;
            if (!elite)
                elite = FindObjectsByType<EnemyUnitController>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                    .FirstOrDefault(a => a && a.IsElite && a.gameObject.scene == gameObject.scene);
            interrupted = true;
            if (elite && elite.isActiveAndEnabled && elite.IsAlive) elite.InterruptSiege(2f);
            return true;
        }

        void Start()
        {
            EnsureSubscribed();
            var service = RunStateService.Active;
            if (service != null && service.State != null && service.FieldActive &&
                service.State.fieldScene == gameObject.scene.name &&
                gameObject.scene.name == (port ? "Era3_GoldenHorn" : "Era3_TheodosianWalls"))
                run = service;
            else
                run = null;
            hero = FindObjectsByType<HeroVitalsAndFervor>(FindObjectsSortMode.None)
                .FirstOrDefault(h => h && h.gameObject.scene == gameObject.scene);
            var all = FindObjectsByType<EnemyUnitController>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(a => a && a.gameObject.scene == gameObject.scene)
                .OrderBy(a => a.transform.position.x).ToArray();
            elite = all.FirstOrDefault(a => a.IsElite);
            if (!hero || !elite) { started = false; return; }
            safe = hero.transform.position;
            eliteHome = elite.transform.position;
            elite.siegeFrames = danger;
            if (chargeEffects != null && chargeEffects.Length > 0) elite.siegeVisuals = this;
            var normal = all.Where(a => !a.IsElite).ToArray();
            int count = normal.Length;
            if (run != null)
                count = Mathf.Min(normal.Length, run.Data.Trial.rosterSizes[port ? 1 : 0]);
            units = Enumerable.Range(0, count)
                .Select(i => normal[Mathf.RoundToInt(i * (normal.Length - 1f) / Mathf.Max(1, count - 1))]).ToArray();
            homes = units.Select(a => a.transform.position).ToArray();
            foreach (var a in all) a.gameObject.SetActive(false);
            batch = run != null && run.State.clearedMask == 0
                ? Mathf.Max(1, run.Data.Trial.waveSize) : 4;
            offset = run != null ? Mathf.Clamp(run.State.fieldBatch, 0, units.Length) : 0;
            var data = run != null ? run.Data : GameDataLoader.LoadAll();
            fallCost = data?.Trial?.fallDamage ?? 1;
            if (port && barricade)
            {
                blastDamage = data.Trial.bomb[Mathf.Clamp((run?.State.eraOrder ?? 3) - 1, 0, data.Trial.bomb.Length - 1)];
                RestoreFireship();
            }
            if (spans != null && run != null)
                for (int i = 0; i < spans.Length; i++)
                    if (spans[i] && run.FieldHas(1 << i)) spans[i].RestoreLowered();
            started = true;
            Activate();
            CombatEventBus.RaiseToast(LocalizationService.Get("hud.siege.objective"));
        }

        public string Objective()
        {
            if (!Active) return string.Empty;
            bool en = LocalizationService.IsEnglish;
            if (CanLaunch && hero && hero.transform.position.x >= mooring.x - 6 &&
                hero.transform.position.x < barricade.transform.position.x && hero.transform.position.y < 3)
                return en ? "Release fireship at 105m · F / strike / shoot" : "105米处解缆撞开海链门 · F / 近战 / 射击";
            string label = port ? (en ? "Harbor · anchors " : "金角湾 · 解双锚 ")
                : (en ? "Walls · ropes " : "断墙 · 放桥 ");
            int left = spans != null ? System.Array.FindIndex(spans, b => b && !b.IsLowered) : -1;
            var foe = units != null ? units.FirstOrDefault(a => a && a.isActiveAndEnabled && a.IsAlive) : null;
            if (elite && elite.isActiveAndEnabled && elite.IsAlive) foe = elite;
            if (EliteDown) foe = null;
            if (foe && (left < 0 || foe.transform.position.x < (left == 0 ? 90 : 228)))
                return label + (en ? "Enemy " : "击败敌人 ") + Mathf.RoundToInt(foe.transform.position.x) +
                    "m " + (hero && hero.transform.position.x < foe.transform.position.x ? "→" : "←");
            if (left >= 0)
                return label + (left == 0 ? "87" : port ? "224" : "222") + "m · F";
            return label + (en ? "Reach flag → 270m" : "前往旗台 → 270m");
        }

        void Activate()
        {
            if (!EliteDown && (offset >= units.Length || eliteEngaged) && !elite.isActiveAndEnabled)
                ActivateElite();
            for (int i = offset; i < Mathf.Min(offset + batch, units.Length); i++)
            {
                var a = units[i];
                if (!a) continue;
                a.transform.position = homes[i];
                a.gameObject.SetActive(true);
                a.Initialize(a.EnemyId);
            }
        }

        private void ActivateElite()
        {
            if (!elite) return;
            eliteEngaged = true;
            elite.transform.position = eliteHome;
            elite.gameObject.SetActive(true);
            elite.Initialize(elite.EnemyId);
            if (hero) elite.SetTarget(hero.transform);
        }

        public void Unlock(int i)
        {
            if (!Active || spans == null || i < 0 || i >= spans.Length) return;
            if (!MarkField(1 << i)) return;
            if (!port && i < drops.Length) drops[i] = Time.time;
            if (port)
            {
                CombatEventBus.RaiseToast((FieldHas(1) ? 1 : 0) + (FieldHas(2) ? 1 : 0) + " / 2");
            }
        }

        public void Fall()
        {
            if (hero && hero.IsAlive && Time.timeScale > 0 && !falling && !done)
            {
                falling = true;
                hero.RecoverFromFall(fallCost, safe);
            }
        }

        void ResetForRespawn()
        {
            dead = false;
            interrupted = false;
            falling = false;
            warnedAboutSpans = false;
            RestoreFireship();
            for (int i = 0; i < drops.Length; i++) drops[i] = -1f;
            if (dropEffects != null)
                foreach (var cue in dropEffects)
                    if (cue) cue.enabled = false;
            foreach (var latch in FindObjectsByType<SiegeLock>(
                         FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (latch && latch.counterweight && latch.gameObject.scene == gameObject.scene)
                    latch.ResetLock();
            foreach (var shot in FindObjectsByType<HostileArrowProjectile>(
                         FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (shot && shot.gameObject.scene == gameObject.scene)
                    shot.gameObject.SetActive(false);
            if (hero) safe = hero.transform.position;
            if (!done)
            {
                victory = -1f;
                if (flag) flag.enabled = port;
            }
            if (eliteEngaged && !EliteDown && elite) ActivateElite();
            Activate();
        }

        void Update()
        {
            if (!Active || done || Time.timeScale <= 0) return;
            UpdateEffects();
            if (!hero.IsAlive)
            {
                dead = true;
                return;
            }
            if (dead) ResetForRespawn();
            AdvanceFireship(Time.deltaTime);
            var p = hero.transform.position;
            // A fast descent can cross a thin trigger between physics samples.
            if (p.y < -5f) { falling = false; Fall(); return; }
            if (p.y >= -.1f) falling = false;
            var movement = hero.GetComponent<HeroMovementController>();
            if (movement && movement.IsGrounded && p.y >= 0 &&
                !(port && p.y > 4 && p.x > 114 && p.x < 163) &&
                (spans == null || spans.All(s => !s || Mathf.Abs(s.transform.position.x - p.x) > 11)))
            {
                safe = p + Vector3.up * .15f;
                falling = false;
            }
            // The commander guards the exit. A skipped soldier elsewhere must not hide this encounter.
            if (!eliteEngaged && !EliteDown && p.x >= eliteHome.x - 22f)
            {
                ActivateElite();
                CombatEventBus.RaiseToast(LocalizationService.Get("hud.siege.elite_arrived"));
            }
            if (units != null)
            {
                for (int j = offset; j < Mathf.Min(offset + batch, units.Length); j++)
                {
                    var enemy = units[j];
                    if (!enemy || !enemy.IsAlive) continue;
                    if (!enemy.gameObject.activeSelf || enemy.transform.position.y < -5)
                    {
                        enemy.transform.position = homes[j];
                        enemy.gameObject.SetActive(true);
                        if (enemy.TryGetComponent<Rigidbody2D>(out var rb)) rb.velocity = Vector2.zero;
                    }
                }
            }
            if (elite && elite.isActiveAndEnabled && elite.IsAlive && elite.transform.position.y < -5f)
            {
                elite.transform.position = eliteHome;
                if (elite.TryGetComponent<Rigidbody2D>(out var body)) body.velocity = Vector2.zero;
            }
            if (units != null && offset < units.Length &&
                units.Skip(offset).Take(batch).All(a => !a || !a.IsAlive))
            {
                offset = Mathf.Min(units.Length, offset + batch);
                if (run != null)
                {
                    run.State.fieldBatch = offset;
                    run.Save();
                }
                if (offset < units.Length || !eliteEngaged)
                    Activate();
            }
            if (EliteDown)
            {
                if (spans != null && spans.Any(s => s && !s.IsLowered))
                {
                    if (!warnedAboutSpans)
                    {
                        warnedAboutSpans = true;
                        CombatEventBus.RaiseToast(LocalizationService.Get("hud.siege.spans_remaining"));
                    }
                    return;
                }
                if (victory < 0)
                {
                    victory = Time.time;
                    CombatEventBus.RaiseToast(LocalizationService.Get("hud.siege.reach_flag"));
                }
                if (exitBeaconRenderer && exitBeaconLitFrames?.Length > 0)
                    exitBeaconRenderer.sprite = exitBeaconLitFrames[(int)((Time.time - victory) * 12) % exitBeaconLitFrames.Length];
                if (flag && raising is { Length: > 0 })
                {
                    flag.enabled = true;
                    flag.sprite = raising[Mathf.Min(raising.Length - 1, (int)((Time.time - victory) * 12))];
                }
                if (Time.time - victory >= 1 && p.x >= 270)
                {
                    if (run != null)
                    {
                        try
                        {
                            run.RecordBattleVictory(run.TrialStageReward(gameObject.scene.name, false), false);
                        }
                        catch (System.IO.IOException)
                        {
                            victory = Time.time;
                            CombatEventBus.RaiseToast(LocalizationService.Get("hud.toast.save_retry"));
                            return;
                        }
                    }
                    done = true;
                    SceneManager.LoadScene("WorldMap_Main");
                }
                return;
            }
        }

        void RestoreFireship()
        {
            if (!port || !barricade) return;
            crossing = blastTime = -1;
            bool closed = !FieldHas(Breached);
            barricade.gameObject.SetActive(closed);
            ship.enabled = closed;
            ship.transform.position = mooring;
            sight.enabled = blast.enabled = false;
            if (closed) mooringLock.ResetLock();
            else mooringLock.Release();
        }

        internal bool Launch()
        {
            if (!CanLaunch) return false;
            crossing = 0;
            sight.enabled = true;
            return true;
        }

        void AdvanceFireship(float dt)
        {
            if (!port || !barricade) return;
            if (blastTime >= 0)
            {
                blastTime += dt;
                int index = (int)(blastTime * 14);
                if (index < blastFrames.Length) blast.sprite = blastFrames[index];
                else { blast.enabled = false; blastTime = -1; }
                return;
            }
            if (!ship.enabled) return;
            ship.sprite = sailing[(int)(Time.time * 12) % sailing.Length];
            if (crossing < 0) return;
            crossing += dt;
            sight.enabled = crossing < .8f;
            if (sight.enabled) sight.sprite = warning[(int)(crossing * 10) % warning.Length];
            float t = Mathf.Clamp01(crossing / 1.65f);
            float gateX = barricade.transform.position.x;
            // Stop when the ram penetrates the near face, before the hull passes through.
            float impact = gateX - barricade.size.x * .5f - ship.sprite.bounds.max.x + .5f;
            ship.transform.position = mooring + Vector3.right * ((impact - mooring.x) * t * t);
            if (t < 1) return;

            crossing = -1;
            ship.enabled = false;
            barricade.gameObject.SetActive(false);
            blastTime = 0;
            blast.sprite = blastFrames[0];
            blast.enabled = true;
            WaterShockwaveBus.EmitShockwave(gateX);
            WaterShockwaveBus.RaiseHeavyImpact(.55f, Vector2.right);
            MarkField(Breached);
            if (units == null) return;
            foreach (var guard in units)
                if (guard && guard.isActiveAndEnabled && guard.IsAlive &&
                    Mathf.Abs(guard.transform.position.x - gateX) <= 6 && guard.transform.position.y < 3)
                    guard.ApplyDamage(new DamagePayload(blastDamage, 0, Vector2.right, 0, true, 0, 0,
                        ship.gameObject, false));
        }
    }
}
