using EpochOfWar.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace EpochOfWar.Combat
{
    public sealed class CampaignSwitch : MonoBehaviour, IShootableTarget, IInteractiveMechanism
    {
        public CampaignField owner;
        public WaterlooBossController boss;
        public int action;
        public Sprite released;
        public bool IsShootableActive => isActiveAndEnabled &&
            (boss ? boss.CanCutFlag && boss.hero && boss.hero.IsAlive :
                owner && owner.hero && owner.CanUse(action));
        public WeakPointTag MechanismTag => WeakPointTag.ChainAnchor;
        public bool CanTrigger(MechanismTriggerKind trigger) => IsShootableActive;

        void Update()
        {
            var keyboard = Keyboard.current;
            if (Time.timeScale <= 0 || keyboard == null || !keyboard.fKey.wasPressedThisFrame ||
                !IsShootableActive) return;
            var hero = boss ? boss.hero : owner.hero;
            if (Mathf.Abs(hero.transform.position.x - transform.position.x) <= 3.2f &&
                Mathf.Abs(hero.transform.position.y - transform.position.y) <= 2.2f)
                Activate();
        }

        public bool OnShotByHeroArrow(Vector2 point, Vector2 direction, GameObject shooter)
            => TriggerMechanism(MechanismTriggerKind.CrossbowShot, point, direction, shooter);

        public bool TriggerMechanism(MechanismTriggerKind trigger, Vector2 point, Vector2 direction, GameObject source)
            => Activate();

        bool Activate()
        {
            if (!IsShootableActive) return false;
            if (boss) boss.CutFlag();
            else owner.Operate(action);
            if (released && !boss && action != 3)
                GetComponent<SpriteRenderer>().sprite = released;
            enabled = false;
            return true;
        }
    }
}
