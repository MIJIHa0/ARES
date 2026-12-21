using EpochOfWar.Core;
using EpochOfWar.Player;
using UnityEngine;

namespace EpochOfWar.Combat
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(SpriteRenderer))]
    public sealed class FireArrowProjectile : MonoBehaviour
    {
        internal const float Gravity = -22f;

        [SerializeField] private Color glowTint = new Color(1f, 0.77f, 0.49f);

        private const float AnimationFps = 16f;
        private const float MaxLifetime = 4f;
        private const float ImpactRadius = 0.13f;
        private const float FlashSeconds = 0.10f;

        private static readonly int WaterLineId = Shader.PropertyToID("_WaterLineWorldY");
        private static readonly int WaterConfiguredId = Shader.PropertyToID("_WaterReflectionConfigured");
        private static readonly RaycastHit2D[] SweepHits = new RaycastHit2D[32];

        private static bool filtersInitialized;
        private static int enemyLayer;
        private static int oneWayPlatformLayer;
        private static ContactFilter2D enemyFilter;
        private static ContactFilter2D descendingFilter;

        private static void EnsureFiltersInitialized()
        {
            if (filtersInitialized)
                return;

            enemyLayer = LayerMask.NameToLayer("Enemy");
            oneWayPlatformLayer = LayerMask.NameToLayer("OneWayPlatform");
            enemyFilter = new ContactFilter2D
            {
                useTriggers = true,
                useLayerMask = true,
                layerMask = LayerMask.GetMask("Enemy")
            };
            descendingFilter = new ContactFilter2D
            {
                useTriggers = true,
                useLayerMask = true,
                layerMask = LayerMask.GetMask("Enemy", "Ground", "OneWayPlatform")
            };
            filtersInitialized = true;
        }

        private SpriteRenderer arrowRenderer;
        private WeaponData defaultWeapon;
        private WeaponData damageWeapon;
        private System.Collections.Generic.HashSet<int> waveTargets;
        private GameObject attackSource;
        private Sprite defaultSprite;
        private Sprite[] arrowFrames;
        private Vector3 origin;
        private Vector3 baseScale;
        private Vector2 initialVelocity;
        private float apexAge;
        private float lastFlightAge;
        private float waterShockwaveStrength;
        private double launchedAt;
        private double impactedAt;
        private bool inFlight;
        private bool explicitElevation;
        private float targetElevation;
        private bool flashing;

        // targetY is retained for callers. The initial velocity defines the arc.
        public void Launch(Vector3 origin, Vector2 initialVelocity, float targetY, Sprite[] arrowFrames,
            float waterShockwaveStrength = 0f)
        {
            defaultWeapon ??= GameDataLoader.LoadAll().GetWeapon("wep_e1_recurve_bow");
            Launch(origin, initialVelocity, targetY, arrowFrames, waterShockwaveStrength, defaultWeapon, null);
        }

        public void Launch(Vector3 origin, Vector2 initialVelocity, float targetY, Sprite[] arrowFrames,
            float waterShockwaveStrength, WeaponData weapon, GameObject source, bool explicitElevation = false,
            System.Collections.Generic.HashSet<int> wave = null)
        {
            EnsureFiltersInitialized();
            if (!arrowRenderer)
            {
                arrowRenderer = GetComponent<SpriteRenderer>();
                defaultSprite = arrowRenderer.sprite;
                baseScale = transform.localScale;
            }

            if (!gameObject.activeSelf)
                gameObject.SetActive(true);

            this.origin = origin;
            this.initialVelocity = initialVelocity;
            this.arrowFrames = arrowFrames;
            this.waterShockwaveStrength = waterShockwaveStrength;
            damageWeapon = weapon;
            waveTargets = wave;
            attackSource = source;
            this.explicitElevation = explicitElevation;
            targetElevation = targetY;
            apexAge = -initialVelocity.y / Gravity;
            lastFlightAge = 0f;
            launchedAt = Time.timeAsDouble;
            inFlight = true;
            flashing = false;
            transform.localScale = baseScale;
            arrowRenderer.color = glowTint;
            arrowRenderer.sprite = defaultSprite;
            SetFrame(0f);
            SetPose(origin, initialVelocity.y);
        }

        private void Update()
        {
            double now = Time.timeAsDouble;
            if (inFlight)
            {
                StepFlight((float)(now - launchedAt), now);
            }
            else if (flashing)
            {
                float flashAge = (float)(now - impactedAt);
                if (flashAge >= FlashSeconds)
                    gameObject.SetActive(false);
                else
                    arrowRenderer.color = new Color(1f, 0.84f, 0.48f, 1f - flashAge / FlashSeconds);
            }
        }

        internal void StepFlight(float age, double now)
        {
            if (!inFlight)
                return;

            if (age >= MaxLifetime)
            {
                gameObject.SetActive(false);
                return;
            }

            bool isDescending = age >= apexAge;
            // Split a frame that crosses the apex so the rising segment still ignores terrain.
            if (isDescending && lastFlightAge < apexAge)
                SweepTo(apexAge, false, now);

            if (inFlight)
                SweepTo(age, isDescending, now);
        }

        private void SweepTo(float age, bool isDescending, double now)
        {
            Vector2 previous = transform.position;
            var point = new Vector3(
                origin.x + initialVelocity.x * age,
                origin.y + initialVelocity.y * age + 0.5f * Gravity * age * age,
                origin.z);
            Collider2D hitCollider = GetImpactCollider(previous, ref point, isDescending);
            bool hitWater = !hitCollider && isDescending && TryGetWaterImpactPoint(previous, ref point);
            SetPose(point, initialVelocity.y + Gravity * age);
            SetFrame(age);
            lastFlightAge = age;

            if (hitCollider || hitWater)
            {
                Impact(now, hitWater);
                if (hitCollider && hitCollider.gameObject.layer == enemyLayer)
                    DamageEnemy(hitCollider, new Vector2(initialVelocity.x, initialVelocity.y + Gravity * age));
                else if (hitCollider)
                    CombatEventBus.RaiseCombatSound(CombatSound.ProjectileTerrain);
            }
        }

        private void OnDisable()
        {
            inFlight = false;
            flashing = false;
        }

        private Collider2D GetImpactCollider(Vector2 previous, ref Vector3 point, bool isDescending)
        {
            Vector2 travel = (Vector2)point - previous;
            float distance = travel.magnitude;
            if (distance <= 0f)
                return null;

            EnsureFiltersInitialized();
            ContactFilter2D filter = isDescending ? descendingFilter : enemyFilter;
            int hitCount = Physics2D.CircleCast(previous, ImpactRadius, travel / distance, filter, SweepHits, distance);
            // CircleCast returns hits in distance order.
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit2D hit = SweepHits[i];
                Collider2D collider = hit.collider;
                if (!collider)
                    continue;
                int layer = collider.gameObject.layer;
                if (layer == enemyLayer && collider.GetComponentInParent<IDamageable>() is { IsAlive: false })
                    continue;
                if (explicitElevation && layer == oneWayPlatformLayer && collider.bounds.max.y > targetElevation + 0.6f)
                    continue;
                if (layer != enemyLayer && collider.isTrigger)
                    continue;
                if (layer == oneWayPlatformLayer &&
                    (previous.y < collider.bounds.max.y - 0.20f || hit.normal.y <= 0.25f))
                    continue;

                point.x = hit.point.x;
                point.y = hit.point.y;
                return collider;
            }

            return null;
        }

        private void DamageEnemy(Collider2D collider, Vector2 velocity)
        {
            if (damageWeapon == null)
                return;

            IDamageable target = collider.GetComponentInParent<IDamageable>();
            if (target == null || !target.IsAlive)
                return;

            int[] frames = damageWeapon.hitstopFrames;
            int hitstop = frames != null && frames.Length > 0 ? frames[0] : 0;
            if (waveTargets != null && target is Component unit && !waveTargets.Add(unit.GetInstanceID()))
                return;
            int amount = damageWeapon.baseDamage;
            if (waveTargets != null && attackSource && attackSource.TryGetComponent(out HeroVitalsAndFervor caster))
                amount = caster.RangedDamage(damageWeapon, true);
            var payload = new DamagePayload(amount, damageWeapon.poiseBreak, velocity.normalized,
                0f, false, waveTargets != null ? 0 : damageWeapon.fervorGainPerHit, hitstop, attackSource ? attackSource : gameObject, true);
            DamageResult result = target.ApplyDamage(payload);
            if (result.Applied && waveTargets != null && target is FerryTarget training)
                training.VolleyHit(attackSource);
            bool showFeedback = attackSource && attackSource.GetComponent<HeroVitalsAndFervor>();
            CombatEventBus.RaiseProjectileImpact(transform.position, payload.Direction, result, showFeedback);
        }

        private static bool TryGetWaterImpactPoint(Vector2 previous, ref Vector3 point)
        {
            if (Shader.GetGlobalFloat(WaterConfiguredId) <= 0.5f)
                return false;

            float waterY = Shader.GetGlobalFloat(WaterLineId);
            if (point.y > waterY)
                return false;

            float fraction = Mathf.InverseLerp(previous.y, point.y, waterY);
            point.x = Mathf.Lerp(previous.x, point.x, fraction);
            point.y = waterY;
            return true;
        }

        private void Impact(double now, bool hitWater)
        {
            inFlight = false;
            if (hitWater && waterShockwaveStrength > 0f)
                WaterShockwaveBus.EmitShockwave(transform.position.x, 2.4f, waterShockwaveStrength);

            impactedAt = now;
            flashing = true;
            transform.localScale = baseScale * 1.45f;
            arrowRenderer.color = new Color(1f, 0.93f, 0.69f);
        }

        private void SetFrame(float time)
        {
            if (arrowFrames == null || arrowFrames.Length == 0)
                return;

            var sprite = arrowFrames[(int)(time * AnimationFps) % arrowFrames.Length];
            if (sprite && arrowRenderer.sprite != sprite)
                arrowRenderer.sprite = sprite;
        }

        private void SetPose(Vector3 position, float verticalSpeed)
        {
            float angle = Mathf.Atan2(verticalSpeed, initialVelocity.x) * Mathf.Rad2Deg;
            transform.SetPositionAndRotation(position, Quaternion.Euler(0f, 0f, angle));
        }
    }
}
