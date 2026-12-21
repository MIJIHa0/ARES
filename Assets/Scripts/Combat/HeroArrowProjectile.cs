using System.Collections.Generic;
using EpochOfWar.Core;
using EpochOfWar.Player;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace EpochOfWar.Combat
{
    [RequireComponent(typeof(SpriteRenderer))]
    public sealed class HeroArrowProjectile : MonoBehaviour
    {
        private const float Gravity = HeroArrowBallistics.Gravity;
        private const float MaxAge = 2.2f;
        private const float MaxTravelDistance = 20f;
        private const float ViewportMargin = 1.2f;
        private readonly List<RaycastHit2D> hits = new List<RaycastHit2D>(24);
        private readonly HashSet<int> piercedTargets = new HashSet<int>(4);
        private static Sprite fallback;
        private ContactFilter2D filter;
        private SpriteRenderer art;
        private Sprite[] frames;
        private HeroVitalsAndFervor hero;
        private WeaponData weapon;
        private Vector2 launchOrigin;
        private Vector2 velocity;
        private float age;
        private int remainingPierces;
        private int enemyLayer;
        private int groundLayer;

        internal static HeroArrowProjectile Create(Scene scene, SpriteRenderer shooter)
        {
            var go = new GameObject("Hero War Arrow");
            if (go.scene != scene)
                SceneManager.MoveGameObjectToScene(go, scene);
            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.sortingLayerID = shooter ? shooter.sortingLayerID : SortingLayer.NameToID("PlayFront");
            renderer.sortingOrder = shooter ? shooter.sortingOrder + 2 : 16;
            var projectile = go.AddComponent<HeroArrowProjectile>();
            go.SetActive(false);
            return projectile;
        }

        public void Launch(Vector3 origin, float sign, WeaponData bow, HeroVitalsAndFervor owner, Sprite[] flightFrames) =>
            LaunchWithDirection(origin, Vector2.right * sign, bow, owner, flightFrames);

        public void LaunchAimed(Vector3 origin, Vector2 direction, WeaponData bow, HeroVitalsAndFervor owner,
            Sprite[] flightFrames) => LaunchWithDirection(origin, direction.normalized, bow, owner, flightFrames);

        private void LaunchWithDirection(Vector3 origin, Vector2 direction, WeaponData bow, HeroVitalsAndFervor owner,
            Sprite[] flightFrames)
        {
            if (!art)
            {
                art = GetComponent<SpriteRenderer>();
                filter = new ContactFilter2D { useTriggers = true };
                filter.SetLayerMask(LayerMask.GetMask("Default", "Enemy", "Ground", "Hazard"));
                enemyLayer = LayerMask.NameToLayer("Enemy");
                groundLayer = LayerMask.NameToLayer("Ground");
            }

            weapon = bow;
            hero = owner;
            frames = flightFrames;
            velocity = direction * (bow.projectileSpeedPx / 16f);
            launchOrigin = origin;
            age = 0f;
            piercedTargets.Clear();
            // Era 2 Heavy Arbalest & Era 3 Arquebus pierce 1 unshielded light-armor enemy!
            remainingPierces = bow != null && (bow.id == "wep_e2_arbalest" || bow.id == "wep_e3_arquebus" || bow.id == "wep_e3_handcannon") ? 1 : 0;
            transform.position = origin;
            UpdatePose();
            gameObject.SetActive(true);
        }

        private void FixedUpdate() => StepFlight(Time.fixedDeltaTime);

        private void StepFlight(float delta)
        {
            age += delta;
            if (!hero || age > MaxAge)
            {
                gameObject.SetActive(false);
                return;
            }

            Vector2 step = velocity * delta + Vector2.down * (0.5f * Gravity * delta * delta);
            velocity.y -= Gravity * delta;
            Vector2 position = transform.position;
            float travelFraction = AllowedTravelFraction(position, step);
            if (travelFraction <= 0f)
            {
                gameObject.SetActive(false);
                return;
            }

            step *= travelFraction;
            Vector2 direction = velocity.normalized;
            int count = gameObject.scene.GetPhysicsScene2D().CircleCast(position, 0.07f, step.normalized,
                step.magnitude, filter, hits);
            for (int i = 0; i < count; i++)
            {
                RaycastHit2D hit = hits[i];
                if (!hit.collider)
                    continue;

                IShootableTarget shootable = hit.collider.GetComponentInParent<IShootableTarget>();
                if (shootable != null && shootable.IsShootableActive &&
                    shootable.OnShotByHeroArrow(hit.point, direction, hero.gameObject))
                {
                    FinishTargetHit(hit.point, direction);
                    return;
                }

                IWeakPointTarget weakPoint = hit.collider.GetComponentInParent<IWeakPointTarget>();
                // Body hits must not detonate a carried powder jar through the entire collider.
                bool bodyHit=weakPoint is Modular.ModularEnemyActor carrier && !carrier.IsElite &&
                    carrier.Tag==WeakPointTag.PowderJar && hit.point.y<hit.collider.bounds.center.y &&
                    GameDataLoader.BalancePreview;
                if (!bodyHit && weakPoint != null && weakPoint.IsWeakPointActive &&
                    weakPoint.OnWeakPointTriggered(MechanismTriggerKind.CrossbowShot, hit.point, direction, hero.gameObject))
                {
                    FinishTargetHit(hit.point, direction);
                    return;
                }

                IInteractiveMechanism mech = hit.collider.GetComponentInParent<IInteractiveMechanism>();
                if (mech != null && mech.CanTrigger(MechanismTriggerKind.CrossbowShot) &&
                    mech.TriggerMechanism(MechanismTriggerKind.CrossbowShot, hit.point, direction, hero.gameObject))
                {
                    FinishTargetHit(hit.point, direction);
                    return;
                }

                int layer = hit.collider.gameObject.layer;
                if (layer == enemyLayer)
                {
                    IDamageable target = hit.collider.GetComponentInParent<IDamageable>();
                    if (target is not Component targetComp || !targetComp || !target.IsAlive ||
                        !piercedTargets.Add(targetComp.GetInstanceID()))
                        continue;

                    int hitstop = weapon.hitstopFrames is { Length: > 0 } ? weapon.hitstopFrames[0] : 0;
                    int arrowDamage=hero.RangedDamage(weapon,false);
                    if(target is EnemyUnitController unit && !unit.IsElite && unit.EnemyId.StartsWith("enm_e2_") && GameDataLoader.BalancePreview)
                        arrowDamage=Mathf.Min(arrowDamage,Mathf.Max(1,unit.MaxHp-1));
                    if(target is Modular.ModularEnemyActor regular && !regular.IsElite && regular.EnemyId.StartsWith("enm_e2_") && GameDataLoader.BalancePreview)
                        arrowDamage=Mathf.Min(arrowDamage,Mathf.Max(1,regular.MaxHp-1));
                    var payload = new DamagePayload(arrowDamage, weapon.poiseBreak, direction, 1f,
                        false, weapon.fervorGainPerHit, hitstop, hero.gameObject, true);
                    DamageResult result = target.ApplyDamage(payload);
                    if(target is Modular.ModularEnemyActor soldier && soldier.EnemyId.StartsWith("enm_e2_"))
                        Debug.Log($"ARES arrow {soldier.EnemyId} damage={result.Applied} remaining={soldier.CurrentHp}/{soldier.MaxHp}");
                    if(target is EnemyUnitController foe && foe.EnemyId.StartsWith("enm_e2_"))
                        Debug.Log($"ARES arrow {foe.EnemyId} damage={arrowDamage} remaining={foe.CurrentHp}/{foe.MaxHp}");
                    hero.ResolveBowImpact(new Vector3(hit.point.x, hit.point.y, transform.position.z),
                        direction, result, weapon);

                    if (!result.BlockedByShield && remainingPierces > 0)
                    {
                        remainingPierces--;
                        continue;
                    }
                }
                else
                {
                    if (layer != groundLayer || hit.collider.isTrigger)
                        continue;

                    CombatEventBus.RaiseCombatSound(CombatSound.ProjectileTerrain);
                }

                gameObject.SetActive(false);
                return;
            }

            transform.position += (Vector3)step;
            if (travelFraction < 1f)
                gameObject.SetActive(false);
            UpdatePose();
        }

        private void FinishTargetHit(Vector2 point, Vector2 direction)
        {
            gameObject.SetActive(false);
            CombatEventBus.RaiseCombatSound(CombatSound.ProjectileTerrain);
            if (hero && hero.TryGetComponent(out CombatFeedbackDirector feedback))
                feedback.ShowTargetSpark(new Vector3(point.x, point.y, transform.position.z), direction);
        }

        private float AllowedTravelFraction(Vector2 position, Vector2 step)
        {
            Vector2 offset = position - launchOrigin;
            const float maxDistanceSquared = MaxTravelDistance * MaxTravelDistance;
            if (offset.sqrMagnitude > maxDistanceSquared)
                return 0f;

            float fraction = 1f;
            if ((offset + step).sqrMagnitude > maxDistanceSquared)
            {
                // Clip the physics sweep at the range boundary, including large fixed steps.
                float dot = Vector2.Dot(offset, step);
                float lengthSquared = step.sqrMagnitude;
                float discriminant = dot * dot + lengthSquared * (maxDistanceSquared - offset.sqrMagnitude);
                fraction = (Mathf.Sqrt(discriminant) - dot) / lengthSquared;
            }

            Camera camera = StageCamera();
            if (!camera)
                return fraction;

            float cameraOffset = position.x - camera.transform.position.x;
            float limit = camera.orthographicSize * camera.aspect + ViewportMargin;
            if (Mathf.Abs(cameraOffset) > limit)
                return 0f;
            if (Mathf.Abs(cameraOffset + step.x) > limit)
                fraction = Mathf.Min(fraction, (Mathf.Sign(step.x) * limit - cameraOffset) / step.x);
            return fraction;
        }

        private Camera StageCamera()
        {
            static bool Matches(Camera candidate, Scene scene, float heroX) =>
                candidate && candidate.isActiveAndEnabled && candidate.gameObject.scene == scene && candidate.orthographic &&
                Mathf.Abs(candidate.transform.position.x - heroX) <=
                candidate.orthographicSize * Mathf.Max(1f, candidate.aspect) + 6f;

            float heroX = hero.transform.position.x;
            Scene scene = gameObject.scene;
            Camera main = Camera.main;
            if (Matches(main, scene, heroX))
                return main;
            foreach (Camera candidate in Camera.allCameras)
            {
                if (Matches(candidate, scene, heroX))
                    return candidate;
            }
            return null;
        }

        private void UpdatePose()
        {
            transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(velocity.y, velocity.x) * Mathf.Rad2Deg);
            Sprite frame = frames is { Length: > 0 } ? frames[(int)(age * 24f) % frames.Length] : null;
            art.sprite = frame ? frame : GetFallback();
        }

        private static Sprite GetFallback()
        {
            if (fallback)
                return fallback;
            const int width = 24;
            const int height = 7;
            var pixels = new Color32[width * height];
            for (int x = 1; x < width; x++)
            {
                pixels[3 * width + x] = x >= 17 ? new Color32(225, 234, 245, 255) : new Color32(183, 133, 78, 255);
                if (x >= 17 && x < 22)
                    pixels[2 * width + x] = pixels[4 * width + x] = new Color32(138, 152, 164, 255);
                if (x < 6)
                    pixels[(x % 3 + 4) * width + x] = new Color32(198, 206, 210, 255);
            }

            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            fallback = Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), 16f);
            fallback.hideFlags = HideFlags.HideAndDontSave;
            return fallback;
        }
    }
}
