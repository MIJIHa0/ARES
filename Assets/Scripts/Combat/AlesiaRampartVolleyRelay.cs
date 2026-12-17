using System.Collections.Generic;
using EpochOfWar.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace EpochOfWar.Combat
{
    [DisallowMultipleComponent]
    public sealed class AlesiaRampartVolleyRelay : MonoBehaviour
    {
        [SerializeField] private Sprite[] fireArrowFrames;
        [SerializeField] private Material arrowMaterial;
        [SerializeField] private Transform[] trenchArcherSquads;
        [SerializeField] private Sprite[] trenchArcherFrames;

        private readonly Queue<NavalVolleyRequest> pending = new Queue<NavalVolleyRequest>();
        private readonly List<FireArrowProjectile> arrows = new List<FireArrowProjectile>();
        private readonly RaycastHit2D[] terrainHits = new RaycastHit2D[1];
        private GameObject arrowRoot;
        private GameDataLoader data;
        private ContactFilter2D terrainFilter;
        private NavalVolleyRequest volley;
        private WeaponData weapon;
        private float shockwaveStrength;
        private float arrowInterval;
        private double firstArrowAt;
        private int nextArrow;
        private bool firing;
        private Transform firingSquad;
        private SpriteRenderer animatedSquad;
        private double drawStartedAt;
        private float drawDuration;

        private void OnEnable() => NavalArcherVolleyBus.OnVolleyRequested += OnVolleyRequested;

        private void OnDisable()
        {
            NavalArcherVolleyBus.OnVolleyRequested -= OnVolleyRequested;
            pending.Clear();
            firing = false;
            ResetSquadAnimation();
        }

        private void OnDestroy()
        {
            if (!arrowRoot)
                return;

            if (Application.isPlaying)
                Destroy(arrowRoot);
            else
                DestroyImmediate(arrowRoot);
        }

        private void OnVolleyRequested(NavalVolleyRequest request)
        {
            if (request.ArrowsPerShip <= 0 ||
                (request.Source && request.Source.scene != gameObject.scene) ||
                (!request.Source && SceneManager.GetActiveScene() != gameObject.scene) ||
                HasActiveTrireme())
                return;

            pending.Enqueue(request);
            AdvanceVolley(Time.timeAsDouble);
        }

        private bool HasActiveTrireme()
        {
            foreach (TriremeArcherCrew crew in FindObjectsByType<TriremeArcherCrew>(UnityEngine.FindObjectsSortMode.None))
            {
                if (crew.isActiveAndEnabled && crew.gameObject.scene == gameObject.scene)
                    return true;
            }
            return false;
        }

        private void Update() => AdvanceVolley(Time.timeAsDouble);

        private void AdvanceVolley(double now)
        {
            AdvanceSquadAnimation(now);
            if (!firing)
            {
                if (pending.Count == 0)
                    return;

                if (HasActiveTrireme())
                {
                    pending.Clear();
                    return;
                }
                StartWave(pending.Dequeue(), now);
            }

            if (now < firstArrowAt)
                return;

            // A crew may have been enabled between the request and its release.
            if (HasActiveTrireme())
            {
                firing = false;
                pending.Clear();
                ResetSquadAnimation();
                return;
            }

            while (nextArrow < volley.ArrowsPerShip && now >= firstArrowAt + nextArrow * arrowInterval)
                FireArrow(nextArrow++);

            firing = nextArrow < volley.ArrowsPerShip;
        }

        private void StartWave(NavalVolleyRequest request, double now)
        {
            if (data == null)
            {
                data = GameDataLoader.LoadAll();
                terrainFilter = new ContactFilter2D
                {
                    useLayerMask = true,
                    layerMask = LayerMask.GetMask("Ground", "OneWayPlatform")
                };
            }

            FervorSkillData skill = data.GetFervorSkill("skill_ranged_shot");
            shockwaveStrength = skill.waterShockwaveStrength;
            volley = request;
            weapon = data.GetWeapon(request.RangedWeaponId) ?? data.GetWeapon("wep_e1_recurve_bow");
            ResetSquadAnimation();
            // Match the trireme's 16-frame windup and release window per requested wave.
            float fps = request.IsScheduledWave ? Mathf.Max(16f, 16f / skill.navalVolleyWaveIntervalSec) : 16f;
            drawDuration = 8f / fps;
            firstArrowAt = now + drawDuration;
            arrowInterval = Mathf.Min(0.24f, 7f / fps) / Mathf.Max(1, request.ArrowsPerShip - 1);
            nextArrow = 0;
            firing = true;
            firingSquad = FindTrenchSquad(request);
            if (firingSquad && trenchArcherFrames is { Length: > 0 } && firingSquad.TryGetComponent(out SpriteRenderer renderer))
            {
                animatedSquad = renderer;
                animatedSquad.flipX = !request.FacingRight;
                drawStartedAt = now;
                animatedSquad.sprite = trenchArcherFrames[0];
            }
        }

        private Transform FindTrenchSquad(NavalVolleyRequest request)
        {
            if (trenchArcherSquads == null)
                return null;

            float sourceX = request.Source ? request.Source.transform.position.x : request.Origin.x;
            float sign = request.FacingRight ? 1f : -1f;
            const float maxLead = 4f;
            Camera camera = StageCamera(sourceX);
            float visibleHalfWidth = camera ? camera.orthographicSize * camera.aspect - 1.5f : 0f;
            float bestDistance = camera ? float.PositiveInfinity : 16f;
            Transform nearest = null;
            foreach (Transform squad in trenchArcherSquads)
            {
                if (!squad || !squad.gameObject.activeInHierarchy)
                    continue;
                if (camera && Mathf.Abs(squad.position.x - camera.transform.position.x) > visibleHalfWidth)
                    continue;

                float delta = squad.position.x - sourceX;
                float distance = Mathf.Abs(delta);
                if (delta * sign <= maxLead && distance <= bestDistance)
                {
                    bestDistance = distance;
                    nearest = squad;
                }
            }
            return nearest;
        }

        private void AdvanceSquadAnimation(double now)
        {
            if (!animatedSquad)
                return;

            // Frame six is the loose pose. The second half plays through the remaining arrows in the wave.
            float progress = (float)(now - drawStartedAt) / (2f * drawDuration);
            if (progress >= 1f)
                ResetSquadAnimation();
            else
                animatedSquad.sprite = trenchArcherFrames[Mathf.FloorToInt(Mathf.Clamp01(progress) * trenchArcherFrames.Length)];
        }

        private void ResetSquadAnimation()
        {
            if (animatedSquad)
                animatedSquad.sprite = trenchArcherFrames[0];
            animatedSquad = null;
        }

        private void FireArrow(int index)
        {
            float sign = volley.FacingRight ? 1f : -1f;
            float focusX = volley.Source ? volley.Source.transform.position.x : volley.Origin.x;
            Camera camera = StageCamera(focusX);
            float leftX = camera ? camera.transform.position.x - camera.orthographicSize * camera.aspect - 2.2f
                : volley.Origin.x - 18f;
            Vector3 origin = firingSquad && firingSquad.gameObject.activeInHierarchy
                ? firingSquad.position + new Vector3(sign * 0.35f, 1.45f, 0f)
                : new Vector3(leftX, volley.Origin.y + 4.8f + (index % 3) * 0.45f);
            Vector2 target = volley.TargetGroundPos;
            if (volley.ArrowsPerShip > 1)
            {
                float radius = volley.HasExplicitTargetElevation ? 1.65f : 3.5f;
                target.x += sign * Mathf.Lerp(-radius, radius, (float)index / (volley.ArrowsPerShip - 1));
            }
            target.y = ResolveTargetY(target);

            float arcHeight = Mathf.Clamp(Mathf.Abs(target.x - origin.x) * 0.32f, 4f, 12f);
            float apex = Mathf.Max(origin.y, target.y) + arcHeight;
            float gravity = -FireArrowProjectile.Gravity;
            float launchY = Mathf.Sqrt(2f * gravity * (apex - origin.y));
            float flightTime = launchY / gravity + Mathf.Sqrt(2f * (apex - target.y) / gravity);
            Vector2 velocity = new Vector2((target.x - origin.x) / flightTime, launchY);
            GetArrow().Launch(origin, velocity, target.y, fireArrowFrames, shockwaveStrength,
                weapon, volley.Source, volley.HasExplicitTargetElevation, volley.WaveTargets);
            if (index == 0)
                CombatEventBus.RaiseCombatSound(CombatSound.VolleyLaunch);
        }

        private Camera StageCamera(float focusX)
        {
            static bool Matches(Camera candidate, Scene scene, float targetX)
            {
                if (!candidate || !candidate.isActiveAndEnabled || candidate.gameObject.scene != scene || !candidate.orthographic)
                    return false;
                float halfW = candidate.orthographicSize * Mathf.Max(1f, candidate.aspect);
                return Mathf.Abs(candidate.transform.position.x - targetX) <= halfW + 6f;
            }

            Camera mainCam = Camera.main;
            if (Matches(mainCam, gameObject.scene, focusX))
                return mainCam;
            foreach (Camera candidate in Camera.allCameras)
            {
                if (candidate.CompareTag("MainCamera") && Matches(candidate, gameObject.scene, focusX))
                    return candidate;
            }
            return null;
        }

        private float ResolveTargetY(Vector2 target)
        {
            bool explicitElevation = volley.HasExplicitTargetElevation;
            float probeY = explicitElevation ? target.y + 1.2f : Mathf.Max(2f, volley.Origin.y, target.y) + 12f;
            float depth = explicitElevation ? 1.8f : 32f;
            if (Physics2D.Raycast(new Vector2(target.x, probeY), Vector2.down, terrainFilter, terrainHits, depth) > 0 &&
                (!explicitElevation || Mathf.Abs(terrainHits[0].point.y - target.y) <= 0.6f))
                return terrainHits[0].point.y;

            if (explicitElevation || Shader.GetGlobalFloat("_WaterReflectionConfigured") <= 0.5f)
                return target.y;
            return Shader.GetGlobalFloat("_WaterLineWorldY");
        }

        private FireArrowProjectile GetArrow()
        {
            foreach (FireArrowProjectile arrow in arrows)
            {
                if (!arrow.gameObject.activeSelf)
                    return arrow;
            }

            if (!arrowRoot)
            {
                arrowRoot = new GameObject("Alesia Rampart Fire Arrows");
                SceneManager.MoveGameObjectToScene(arrowRoot, gameObject.scene);
            }
            var go = new GameObject("Fire Arrow");
            go.transform.SetParent(arrowRoot.transform, false);
            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.sortingLayerName = "PlayFront";
            renderer.sortingOrder = 14;
            if (arrowMaterial)
                renderer.sharedMaterial = arrowMaterial;
            var projectile = go.AddComponent<FireArrowProjectile>();
            arrows.Add(projectile);
            return projectile;
        }
    }
}
