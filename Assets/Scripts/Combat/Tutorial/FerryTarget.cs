using UnityEngine;
using EpochOfWar.Core;

namespace EpochOfWar.Combat
{
    public class FerryTarget : MonoBehaviour, INavalVolleyTarget, IShootableTarget
    {
        public FerryDirector owner;
        public int id;

        [Header("V5 Ferry Animated Sprites (optional)")]
        public Sprite[] idleFrames;
        public Sprite[] attackFrames;
        public Sprite[] hitFrames;
        public Sprite[] deathFrames;
        public Sprite cutSprite;
        public SpriteRenderer snap;
        public Sprite[] snapFrames;
        public FerryTarget splashVictim;
        bool retiring, splashed;
        bool Cauldron => id == 13 || id == 28;
        public Sprite[] arrowFrames;
        public Material arrowMaterial;
        public Material barMaterial;

        public int MaxHp => id == 26 ? 105 : id == 24 ? 45 : 30;
        public int CurrentHp { get; private set; }
        public bool IsAlive => CurrentHp > 0 && isActiveAndEnabled && !retiring;
        public Bounds BodyBounds => GetComponent<BoxCollider2D>().bounds;
        public bool IsShootableActive => IsAlive && !cut && (id == 6 || id == 11 || Mechanism);
        public bool IsCut => cut;
        bool Mechanism => id == 13 || id == 16 || id == 27 || id == 28;
        bool Soldier => id >= 24 && id <= 26;
        bool Dummy => id == 5 || id == 8 || id == 11 || id == 18 || id == 30 || id == 31;
        bool RopePost => id == 16 || id == 27;

        float clock, flash, aim, aimY;
        SpriteRenderer art;
        Collider2D bodyCollider;
        bool dodged, cut, dead;
        float idleTime, attackTime, hitElapsed, hitDuration, deathElapsed;
        bool hitPlaying;
        Sprite baseIdleSprite;

        // Archer projectile visual (id == 25)
        Transform arrowRoot;
        SpriteRenderer arrowSr;
        float arrowTime = -1f;
        Vector3 arrowFrom, arrowTo;

        // World-space soldier HP bar (id == 24, 25, 26)
        Transform barRoot;
        Transform barFill;
        const float BarWidth = 1.5f;
        const float BarHeight = 0.16f;

        // Straw burst for training dummies
        Transform burstRoot;
        SpriteRenderer[] burstBits;
        Vector2[] burstVelocities;
        float burstTime = -1f;
        int hitCount;

        static Sprite s_WhiteSprite;

        public bool Warning => clock > 0 && clock <= 1.5f;
        public float Aim => aim;
        public float AimY => aimY;
        public bool Recovery => clock > 2 && clock <= 3.5f;
        public bool Counter => Recovery && dodged;

        void Awake()
        {
            CurrentHp = MaxHp;
            art = GetComponentInChildren<SpriteRenderer>(true);
            bodyCollider = GetComponent<Collider2D>();
            if (idleFrames != null && idleFrames.Length > 0)
                baseIdleSprite = idleFrames[0];
            if (art != null && art.sprite == null && baseIdleSprite != null)
                art.sprite = baseIdleSprite;
            if (Soldier)
                BuildHpBar();
            if (id == 25)
                BuildArrowVisual();
            if (Dummy)
                BuildStrawBurst();
        }

        void OnEnable()
        {
            CurrentHp = MaxHp;
            retiring = splashed = false;
            if (snap) snap.enabled = false;
            dodged = false;
            cut = false;
            dead = false;
            clock = 0f;
            flash = 0f;
            aim = 0f;
            aimY = 0f;
            idleTime = 0f;
            attackTime = 0f;
            hitElapsed = 0f;
            hitDuration = 0f;
            deathElapsed = 0f;
            hitPlaying = false;
            arrowTime = -1f;
            burstTime = -1f;
            if (arrowRoot != null)
                arrowRoot.gameObject.SetActive(false);
            StopStrawBurst();
            if (bodyCollider != null)
                bodyCollider.enabled = true;
            if (art != null)
            {
                art.color = Color.white;
                if (Cauldron) art.transform.localPosition = Vector3.down * 1.75f;
                Sprite idle = baseIdleSprite;
                if (idle == null && idleFrames != null && idleFrames.Length > 0)
                    idle = idleFrames[0];
                if (idle != null)
                    art.sprite = idle;
            }
            if (barRoot != null)
                barRoot.gameObject.SetActive(true);
            RefreshHpBar();
            ApplyFrame(baseIdleSprite);
        }

        void OnDisable()
        {
            if (arrowRoot != null)
                arrowRoot.gameObject.SetActive(false);
            StopStrawBurst();
        }

        public void Cut()
        {
            if (cut) return;
            cut = true;
            dead = false;
            hitPlaying = false;
            if (bodyCollider != null)
                bodyCollider.enabled = false;
            if (art != null)
            {
                Sprite s = cutSprite != null ? cutSprite : baseIdleSprite;
                if (s != null)
                    art.sprite = s;
                art.color = Color.white;
            }
        }

        public void Kill()
        {
            if (CurrentHp <= 0) return;
            CurrentHp = 0;
            EnterDeath();
        }

        public bool OnShotByHeroArrow(Vector2 point, Vector2 direction, GameObject shooter)
        {
            if (owner == null || shooter != owner.hero.gameObject || !IsShootableActive) return false;
            if (id == 6 || id == 11) TriggerHit();
            if (Cauldron) Drop(direction);
            else if (owner.Shoot(id, direction) && RopePost) Cut();
            return true;
        }

        public void Retire()
        {
            if (!hitPlaying) { gameObject.SetActive(false); return; }
            retiring = true;
            if (bodyCollider) bodyCollider.enabled = false;
        }

        bool Drop(Vector2 direction)
        {
            // Shoot can synchronously advance the lesson and retire this target.
            TriggerHit();
            if (!owner.Shoot(id, direction)) { hitPlaying = false; return false; }
            if (snap) { snap.sprite = snapFrames[0]; snap.enabled = true; }
            Retire();
            return true;
        }

        public void VolleyHit(GameObject shooter)
        {
            if (id == 19 && owner != null && shooter == owner.hero.gameObject)
                owner.Volley();
        }

        public DamageResult ApplyDamage(in DamagePayload hit)
        {
            if (!IsAlive || !hit.IsPlayerAttack || cut) return default;
            if (id == 28 && owner && Drop(Vector2.down))
                return new DamageResult(true, false, false, false, false, 0);
            if (Mechanism) return default;
            bool blocked = (id == 9 || id == 24) && owner != null && owner.X < transform.position.x && !hit.GuardBreak;
            int damage = Mathf.Max(1, blocked ? hit.Amount / 3 : hit.Amount);
            flash = 0.14f;
            TriggerHit();
            if (Soldier)
            {
                CurrentHp = Mathf.Max(0, CurrentHp - damage);
                RefreshHpBar();
                if (CurrentHp == 0)
                    EnterDeath();
            }
            return new DamageResult(true, blocked, hit.GuardBreak, false, CurrentHp == 0, damage);
        }

        void EnterDeath()
        {
            dead = true;
            hitPlaying = false;
            clock = 0f;
            deathElapsed = 0f;
            if (bodyCollider != null)
                bodyCollider.enabled = false;
            if (barRoot != null)
                barRoot.gameObject.SetActive(false);
            if (arrowRoot != null)
                arrowRoot.gameObject.SetActive(false);
            StopStrawBurst();
            if (art != null)
                art.color = Color.white;
            ApplyFrame(deathFrames != null && deathFrames.Length > 0 ? deathFrames[0] : baseIdleSprite);
        }

        void TriggerHit()
        {
            if (cut || dead) return;
            var frames = hitFrames;
            if (frames == null || frames.Length == 0) return;
            hitCount++;
            hitPlaying = true;
            hitElapsed = 0f;
            hitDuration = Cauldron ? 1f : Dummy ? 0.55f : 0.65f;
            ApplyFrame(frames[0]);
            if (Dummy)
                StartStrawBurst();
        }

        void Update()
        {
            if (CampaignShell.Paused) return;
            float dt = Time.deltaTime;
            flash -= dt;
            if (!dead && !cut && owner != null)
                UpdateFacing();
            if (!dead && !cut && owner != null && (id == 7 || Soldier))
                UpdateAi(dt);
            UpdateAnimation(dt);
            UpdateArrow(dt);
            UpdateStrawBurst(dt);
            UpdateTint();
            UpdateHpBarTransform();
            if (barRoot != null && barRoot.gameObject.activeSelf)
                RefreshHpBar();
        }

        void UpdateFacing()
        {
            if (art == null || owner == null) return;
            if (id == 9 || id == 24)
                art.flipX = true;
            else if (id == 7 || id == 19 || id == 25 || id == 26)
                art.flipX = owner.X < transform.position.x;
        }

        void UpdateAi(float dt)
        {
            UpdateFacing();
            float distance = Mathf.Abs(owner.X - transform.position.x);
            if (clock <= 0f)
            {
                if (distance > (id == 25 ? 10f : 4f) || (Soldier && owner.X < 120f)) return;
                clock = 1.51f;
            }
            float previous = clock;
            clock -= dt;
            if (previous > 1.5f && clock <= 1.5f)
            {
                if (id == 25)
                {
                    aim = owner.X;
                    aimY = owner.hero.transform.position.y;
                }
                else
                {
                    aim = transform.position.x + Mathf.Sign(owner.X - transform.position.x) * 1.6f;
                    aimY = transform.position.y;
                }
                attackTime = 0f;
            }
            if (previous > 0f && clock <= 0f)
            {
                float heroY = owner.hero.transform.position.y;
                bool verticalDodge = id == 25
                    ? Mathf.Abs(heroY - aimY) > 1.6f
                    : Mathf.Abs(heroY - transform.position.y) > 1.6f;
                dodged = Mathf.Abs(owner.X - aim) > (id == 25 ? 1.3f : 1.8f) || verticalDodge ||
                    (id == 7 && owner.InHeroDodgeWindow);
                if (!dodged)
                    DamageRules.ApplyHostileDamage(owner.hero,
                        owner.X >= transform.position.x ? Vector2.right : Vector2.left, 1, gameObject,
                        poiseDamage: 0, hitstopFrames: 0, attackId: DamageRules.NewAttackId());
                if (id == 25)
                    LaunchArrow();
                clock = 3.5f;
                if (distance > 11f) clock = 0f;
            }
        }

        void UpdateAnimation(float dt)
        {
            if (art == null) return;
            if (cut)
            {
                return;
            }
            if (dead)
            {
                if (deathFrames != null && deathFrames.Length > 0)
                {
                    deathElapsed += dt;
                    int frame = Mathf.Min((int)(deathElapsed * 12f), deathFrames.Length - 1);
                    ApplyFrame(deathFrames[frame]);
                }
                else
                {
                    ApplyFrame(baseIdleSprite);
                }
                return;
            }
            if (hitPlaying && hitFrames != null && hitFrames.Length > 0)
            {
                hitElapsed += dt;
                float t = hitDuration > 0.0001f ? Mathf.Clamp01(hitElapsed / hitDuration) : 1f;
                int frame = Mathf.Clamp((int)(t * hitFrames.Length), 0, hitFrames.Length - 1);
                if (Cauldron)
                {
                    float fall = Mathf.Clamp01((hitElapsed * 12f - 3f) / 5f);
                    float ground = splashVictim ? splashVictim.transform.position.y : 0f;
                    art.transform.position = new Vector3(transform.position.x,
                        Mathf.Lerp(transform.position.y - 1.75f, ground, fall * fall));
                    if (snap && snap.enabled)
                    {
                        int index = (int)(hitElapsed * 20f);
                        if (index < snapFrames.Length) snap.sprite = snapFrames[index];
                        else snap.enabled = false;
                    }
                    if (frame >= 8 && !splashed)
                    {
                        splashed = true;
                        if (splashVictim && splashVictim.IsAlive) splashVictim.Kill();
                    }
                }
                ApplyFrame(hitFrames[frame]);
                if (hitElapsed >= hitDuration)
                {
                    hitPlaying = false;
                    if (retiring) gameObject.SetActive(false);
                }
                return;
            }
            if (Warning && attackFrames != null && attackFrames.Length > 0)
            {
                attackTime += dt;
                int frame = Mathf.Min((int)(attackTime * 12f), attackFrames.Length - 1);
                ApplyFrame(attackFrames[frame]);
                return;
            }
            if (idleFrames != null && idleFrames.Length > 1)
            {
                idleTime += dt;
                int frame = (int)(idleTime * 10f) % idleFrames.Length;
                ApplyFrame(idleFrames[frame]);
                return;
            }
            if (baseIdleSprite != null && art.sprite != baseIdleSprite)
                art.sprite = baseIdleSprite;
        }

        void ApplyFrame(Sprite sprite)
        {
            if (art == null || sprite == null) return;
            if (art.sprite != sprite)
                art.sprite = sprite;
        }

        void UpdateTint()
        {
            if (art == null) return;
            if (cut)
            {
                art.color = Color.white;
                return;
            }
            if (dead)
            {
                art.color = new Color(0.84f, 0.80f, 0.78f, 1f);
                return;
            }
            if (flash > 0f)
            {
                art.color = new Color(1f, 0.58f, 0.50f, 1f);
                return;
            }
            if (Warning)
            {
                float pulse = 0.86f + 0.14f * Mathf.Sin(Time.time * 22f);
                art.color = new Color(1f, 0.66f + 0.16f * pulse, 0.30f + 0.12f * pulse, 1f);
                return;
            }
            art.color = Color.white;
        }

        // ---------- World-space HP bar ----------
        static Sprite WhitePixelSprite()
        {
            if (s_WhiteSprite != null) return s_WhiteSprite;
            var tex = new Texture2D(16, 16, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                name = "FerryTargetWhitePixel"
            };
            var colors = new Color[256];
            for (int i = 0; i < colors.Length; i++) colors[i] = Color.white;
            tex.SetPixels(colors);
            tex.Apply(false, false);
            s_WhiteSprite = Sprite.Create(tex, new Rect(0, 0, 16, 16), new Vector2(0.5f, 0.5f), 16f);
            s_WhiteSprite.name = "FerryTargetWhitePixel";
            return s_WhiteSprite;
        }

        void BuildHpBar()
        {
            if (barRoot != null) return;
            Sprite white = WhitePixelSprite();
            var rootGo = new GameObject("WorldHpBar");
            barRoot = rootGo.transform;
            barRoot.SetParent(transform, false);
            barRoot.localPosition = new Vector3(0f, 3.2f, 0f);

            var backGo = new GameObject("Back");
            backGo.transform.SetParent(barRoot, false);
            var backSr = backGo.AddComponent<SpriteRenderer>();
            backSr.sprite = white;
            if (barMaterial != null) backSr.sharedMaterial = barMaterial;
            backSr.sortingLayerName = "PlayFront";
            backSr.sortingOrder = 20;
            backSr.color = new Color(0.07f, 0.055f, 0.075f, 0.95f);
            backGo.transform.localScale = new Vector3(BarWidth + 0.09f, BarHeight + 0.08f, 1f);

            var fillGo = new GameObject("Fill");
            barFill = fillGo.transform;
            barFill.SetParent(barRoot, false);
            var fillSr = fillGo.AddComponent<SpriteRenderer>();
            fillSr.sprite = white;
            if (barMaterial != null) fillSr.sharedMaterial = barMaterial;
            fillSr.sortingLayerName = "PlayFront";
            fillSr.sortingOrder = 21;
            fillSr.color = new Color(0.95f, 0.78f, 0.42f, 1f);
            barFill.localScale = new Vector3(BarWidth, BarHeight, 1f);
            RefreshHpBar();
        }

        void RefreshHpBar()
        {
            if (barRoot == null || barFill == null) return;
            float ratio = MaxHp > 0 ? Mathf.Clamp01((float)CurrentHp / MaxHp) : 0f;
            barFill.localScale = new Vector3(Mathf.Max(0.001f, BarWidth * ratio), BarHeight, 1f);
            barFill.localPosition = new Vector3(-BarWidth * 0.5f + BarWidth * ratio * 0.5f, 0f, 0f);
        }

        void UpdateHpBarTransform()
        {
            if (barRoot == null || !barRoot.gameObject.activeSelf) return;
            float top = transform.position.y + 2.9f;
            if (art != null && art.sprite != null)
                top = art.bounds.max.y + 0.36f;
            barRoot.position = new Vector3(transform.position.x, top, 0f);
        }

        // ---------- Archer projectile visual ----------
        void BuildArrowVisual()
        {
            if (arrowRoot != null) return;
            var go = new GameObject("HostileArrowVFX");
            arrowRoot = go.transform;
            arrowRoot.SetParent(transform, false);
            arrowRoot.localPosition = Vector3.zero;
            arrowSr = go.AddComponent<SpriteRenderer>();
            if (arrowFrames != null && arrowFrames.Length > 0)
                arrowSr.sprite = arrowFrames[0];
            if (arrowMaterial != null) arrowSr.sharedMaterial = arrowMaterial;
            arrowSr.sortingLayerName = "PlayFront";
            arrowSr.sortingOrder = 25;
            arrowSr.color = new Color(1f, 0.86f, 0.56f, 1f);
            go.SetActive(false);
        }

        void LaunchArrow()
        {
            if (arrowRoot == null || arrowSr == null) return;
            if (arrowFrames == null || arrowFrames.Length == 0) return;
            float targetY = id == 25 ? aimY
                : (owner != null && owner.hero != null ? owner.hero.transform.position.y : transform.position.y);
            arrowFrom = transform.position + new Vector3(0f, 1.45f, 0f);
            arrowTo = new Vector3(aim, targetY + 1.25f, 0f);
            arrowTime = 0f;
            arrowSr.sprite = arrowFrames[0];
            arrowRoot.gameObject.SetActive(true);
            UpdateArrowPosition(0f);
        }

        void UpdateArrow(float dt)
        {
            if (arrowTime < 0f || arrowRoot == null) return;
            arrowTime += dt;
            const float flight = 0.28f;
            float t = arrowTime / flight;
            if (t >= 1f)
            {
                arrowTime = -1f;
                arrowRoot.gameObject.SetActive(false);
                return;
            }
            UpdateArrowPosition(t);
        }

        void UpdateArrowPosition(float t)
        {
            if (arrowRoot == null) return;
            Vector3 pos = Vector3.Lerp(arrowFrom, arrowTo, t);
            Vector3 delta = arrowTo - arrowFrom;
            if (delta.sqrMagnitude > 0.0001f)
                arrowRoot.rotation = Quaternion.FromToRotation(Vector3.right, delta.normalized);
            arrowRoot.position = pos;
            if (arrowSr != null && arrowFrames != null && arrowFrames.Length > 0)
            {
                int frame = Mathf.Clamp((int)(t * arrowFrames.Length), 0, arrowFrames.Length - 1);
                if (arrowSr.sprite != arrowFrames[frame]) arrowSr.sprite = arrowFrames[frame];
            }
        }

        // ---------- Straw burst for dummy hits ----------
        void BuildStrawBurst()
        {
            if (burstRoot != null) return;
            Sprite white = WhitePixelSprite();
            var rootGo = new GameObject("StrawBurst");
            burstRoot = rootGo.transform;
            burstRoot.SetParent(transform, false);
            burstRoot.localPosition = Vector3.zero;
            const int count = 6;
            burstBits = new SpriteRenderer[count];
            burstVelocities = new Vector2[count];
            for (int i = 0; i < count; i++)
            {
                var bitGo = new GameObject("StrawBit_" + i);
                bitGo.transform.SetParent(burstRoot, false);
                var sr = bitGo.AddComponent<SpriteRenderer>();
                sr.sprite = white;
                if (barMaterial != null) sr.sharedMaterial = barMaterial;
                sr.sortingLayerName = "PlayFront";
                sr.sortingOrder = 22;
                sr.color = new Color(0.95f, 0.80f, 0.44f, 1f);
                bitGo.transform.localScale = new Vector3(0.14f, 0.16f, 1f);
                bitGo.SetActive(false);
                burstBits[i] = sr;
            }
            burstRoot.gameObject.SetActive(false);
        }

        void StartStrawBurst()
        {
            if (burstRoot == null || burstBits == null) return;
            burstTime = 0f;
            burstRoot.gameObject.SetActive(true);
            Vector3 origin = art != null && art.sprite != null
                ? new Vector3(art.bounds.center.x, art.bounds.center.y + 0.25f, 0f)
                : transform.position + new Vector3(0f, 1.6f, 0f);
            Vector3 localOrigin = origin - transform.position;
            for (int i = 0; i < burstBits.Length; i++)
            {
                float angle = (i * 1.15f + hitCount * 0.63f) * Mathf.Rad2Deg % 360f;
                float rad = angle * Mathf.Deg2Rad;
                float spread = 0.25f + 0.1f * (i % 3);
                Vector3 offset = new Vector3(Mathf.Cos(rad) * spread, Mathf.Sin(rad) * spread * 0.7f, 0f);
                burstBits[i].transform.localPosition = localOrigin + offset;
                burstBits[i].transform.localScale = new Vector3(0.14f, 0.16f, 1f);
                burstBits[i].color = new Color(0.95f, 0.80f, 0.44f, 1f);
                burstVelocities[i] = new Vector2(Mathf.Cos(rad) * (1.6f + 0.4f * (i % 3)), Mathf.Sin(rad) * 1.5f + 1.4f);
                burstBits[i].gameObject.SetActive(true);
            }
        }

        void UpdateStrawBurst(float dt)
        {
            if (burstTime < 0f || burstRoot == null || burstBits == null) return;
            burstTime += dt;
            const float duration = 0.42f;
            if (burstTime >= duration)
            {
                StopStrawBurst();
                return;
            }
            float ratio = burstTime / duration;
            float alpha = 1f - ratio;
            float scale = Mathf.Lerp(0.14f, 0.04f, ratio);
            for (int i = 0; i < burstBits.Length; i++)
            {
                if (!burstBits[i].gameObject.activeSelf) continue;
                Vector2 v = burstVelocities[i];
                v.y -= 7.5f * dt;
                burstVelocities[i] = v;
                burstBits[i].transform.localPosition += (Vector3)(v * dt);
                burstBits[i].transform.localScale = new Vector3(scale, scale * 1.15f, 1f);
                Color c = burstBits[i].color;
                c.a = alpha;
                burstBits[i].color = c;
            }
        }

        void StopStrawBurst()
        {
            burstTime = -1f;
            if (burstRoot != null) burstRoot.gameObject.SetActive(false);
            if (burstBits != null)
            {
                for (int i = 0; i < burstBits.Length; i++)
                    if (burstBits[i] != null) burstBits[i].gameObject.SetActive(false);
            }
        }
    }
}
