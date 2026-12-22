#nullable disable
using EpochOfWar.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace EpochOfWar.Combat
{
    [RequireComponent(typeof(SpriteRenderer))]
    public sealed class SiegeLock : MonoBehaviour, IInteractiveMechanism, IShootableTarget
    {
        public ShootableRopeDrawbridge bridge;
        public SiegeProgress counterweight;
        public StRomanusBossController boss;
        public Sprite open;
        public SpriteRenderer pontoon;
        public Sprite submerged;
        public SpriteRenderer companion;
        public Sprite companionOpen;
        public Vector3 releasedOffset;
        Sprite original;
        Vector3 home;

        public WeakPointTag MechanismTag => WeakPointTag.ChainAnchor;
        public bool IsShootableActive => isActiveAndEnabled && (bridge ? bridge.IsShootableActive :
            boss ? boss.IsActive && boss.IsAlive : counterweight && counterweight.Active);

        void Awake()
        {
            original = GetComponent<SpriteRenderer>().sprite;
            home = transform.localPosition;
        }

        public void ResetLock()
        {
            GetComponent<SpriteRenderer>().sprite = original;
            transform.localPosition = home;
            enabled = true;
        }

        public bool CanTrigger(MechanismTriggerKind kind) => IsShootableActive;

        public bool TriggerMechanism(MechanismTriggerKind kind, Vector2 p, Vector2 d, GameObject source)
            => OnShotByHeroArrow(p, d, source);

        public bool OnShotByHeroArrow(Vector2 p, Vector2 d, GameObject source)
        {
            if (!IsShootableActive) return false;
            if (bridge) return bridge.OnShotByHeroArrow(p, d, source);
            if (boss) boss.TriggerCounterweightStagger(2.4f);
            else if (!counterweight.BreakGun()) return false;
            Release();
            return true;
        }

        void Release()
        {
            if (open) GetComponent<SpriteRenderer>().sprite = open;
            if (companion) companion.sprite = companionOpen;
            transform.localPosition += releasedOffset;
            enabled = false;
        }

        void Update()
        {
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
            if (!boss || !IsShootableActive || !boss.hero || !boss.hero.IsAlive ||
                Time.timeScale <= 0f || Keyboard.current?.fKey.wasPressedThisFrame != true) return;
            Vector2 p = boss.hero.transform.position;
            if (Vector2.Distance(p, transform.position) < 4f)
                OnShotByHeroArrow(p, Vector2.down, boss.hero.gameObject);
        }
    }
}
