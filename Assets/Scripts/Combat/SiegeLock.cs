#nullable disable
using EpochOfWar.Core;
using EpochOfWar.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace EpochOfWar.Combat
{
    [RequireComponent(typeof(SpriteRenderer))]
    public sealed class SiegeLock : MonoBehaviour, IInteractiveMechanism, IShootableTarget
    {
        public ShootableRopeDrawbridge bridge;
        public SiegeProgress counterweight, fireship;
        public UnityEngine.Rendering.Universal.Light2D lantern;
        public StRomanusBossController boss;
        public Sprite open;
        public SpriteRenderer pontoon;
        public Sprite submerged;
        public SpriteRenderer companion;
        public Sprite companionOpen;
        public Vector3 releasedOffset;
        Sprite original;
        Vector3 home;
        bool released;
        bool captured;

        public WeakPointTag MechanismTag => WeakPointTag.ChainAnchor;
        public bool IsShootableActive
        {
            get
            {
                EnsureCaptured();
                if (!isActiveAndEnabled || released) return false;
                if (fireship) return fireship.CanLaunch;
                if (bridge) return bridge.IsShootableActive;
                if (boss) return boss.IsActive && boss.IsAlive;
                return counterweight != null;
            }
        }

        void Awake()
        {
            EnsureCaptured();
        }

        void EnsureCaptured()
        {
            if (captured) return;
            captured = true;
            var renderer = GetComponent<SpriteRenderer>();
            if (renderer) original = renderer.sprite;
            home = transform.localPosition;
        }

        public void ResetLock()
        {
            EnsureCaptured();
            GetComponent<SpriteRenderer>().sprite = original;
            transform.localPosition = home;
            if (lantern) lantern.enabled = true;
            released = false;
            enabled = true;
        }

        public bool CanTrigger(MechanismTriggerKind kind) => IsShootableActive;

        public bool TriggerMechanism(MechanismTriggerKind kind, Vector2 p, Vector2 d, GameObject source)
            => OnShotByHeroArrow(p, d, source);

        public bool OnShotByHeroArrow(Vector2 p, Vector2 d, GameObject source)
        {
            if (!IsShootableActive) return false;
            if (bridge) return bridge.OnShotByHeroArrow(p, d, source);
            if (fireship)
            {
                if (!fireship.Launch()) return false;
            }
            else if (boss) boss.TriggerCounterweightStagger(2.4f);
            else if (counterweight && !counterweight.BreakGun()) return false;
            Release();
            return true;
        }

        internal void Release()
        {
            EnsureCaptured();
            if (open) GetComponent<SpriteRenderer>().sprite = open;
            if (companion) companion.sprite = companionOpen;
            transform.localPosition += releasedOffset;
            if (lantern) lantern.enabled = false;
            released = true;
            enabled = false;
        }

        void Update()
        {
            if (lantern) lantern.intensity = 2.4f + 1.2f * Mathf.Sin(Time.time * 5f);
            if (bridge && !bridge.IsShootableActive)
            {
                if (companion) companion.sprite = companionOpen;
                if (bridge.IsLowered)
                {
                    if (pontoon) pontoon.sprite = submerged;
                    Release();
                }
                return;
            }
            if (!IsShootableActive || Time.timeScale <= 0f ||
                Keyboard.current?.fKey.wasPressedThisFrame != true) return;
            HeroVitalsAndFervor hero = boss && boss.hero ? boss.hero : null;
            if (!hero || hero.gameObject.scene != gameObject.scene)
            {
                hero = null;
                foreach (var candidate in FindObjectsByType<HeroVitalsAndFervor>(
                             FindObjectsInactive.Include, FindObjectsSortMode.None))
                    if (candidate && candidate.gameObject.scene == gameObject.scene)
                    {
                        hero = candidate;
                        break;
                    }
            }
            if (!hero || !hero.IsAlive) return;
            Vector2 p = hero.transform.position;
            if (Mathf.Abs(p.x - transform.position.x) < 4f &&
                Mathf.Abs(p.y - transform.position.y) <= 2.5f)
                OnShotByHeroArrow(p, Vector2.down, hero.gameObject);
        }
    }
}
