using EpochOfWar.Core;
using UnityEngine;

namespace EpochOfWar.Combat
{
    [DisallowMultipleComponent]
    public sealed class ShootableRopeDrawbridge : MonoBehaviour, IShootableTarget
    {
        [SerializeField] private Transform bridgeLeafPivot;
        [SerializeField] private GameObject ropeVisual;
        [SerializeField] private Collider2D ropeHitCollider;
        [SerializeField] private Collider2D walkableBridgeCollider;
        [SerializeField] private Collider2D raisedLeafCollider;
        [SerializeField] private Collider2D raisedAirWallCollider;
        [SerializeField] private float raisedAngleDeg = 78f;
        [SerializeField] private float loweredAngleDeg;
        [SerializeField, Min(0f)] private float dropDurationSec = 0.55f;
        [SerializeField, Min(1f)] private float airWallHeight = 8f;

        public SiegeProgress siege;
        public int slot;
        public void RestoreLowered()
        {
            if (IsLowered) return;
            ropeCut = true;
            dropElapsed = dropDurationSec;
            if (ropeHitCollider) ropeHitCollider.enabled = false;
            if (raisedLeafCollider) raisedLeafCollider.enabled = false;
            HideRopeVisual();
            IsLowered = true;
            SetLeafAngle(loweredAngleDeg);
            if (raisedAirWallCollider) raisedAirWallCollider.enabled = false;
            if (walkableBridgeCollider) walkableBridgeCollider.enabled = true;
        }
        private bool ropeCut;
        private float dropElapsed;

        public bool IsShootableActive => isActiveAndEnabled && bridgeLeafPivot && !ropeCut;
        public bool IsLowered { get; private set; }
        public Collider2D RaisedAirWallCollider => raisedAirWallCollider;

        private void Reset()
        {
            if (!TryGetComponent(out ropeHitCollider))
            {
                BoxCollider2D box = gameObject.AddComponent<BoxCollider2D>();
                box.size = new Vector2(1.1f, 1.4f);
                ropeHitCollider = box;
            }
            ropeHitCollider.isTrigger = true;
        }

        private void Awake()
        {
            if (!ropeHitCollider)
                TryGetComponent(out ropeHitCollider);
            EnsureRaisedAirWall();
            if (walkableBridgeCollider)
                walkableBridgeCollider.enabled = false;
            if (raisedLeafCollider)
                raisedLeafCollider.enabled = true;
            SetLeafAngle(raisedAngleDeg);
        }

        private void Start()
        {
            if (IsLowered || RunStateService.Active?.FieldHas(1 << slot) == true)
                return;
            CombatEventBus.RaiseToast(LocalizationService.Get("hud.toast.drawbridge_dash_hint"));
        }

        public bool OnShotByHeroArrow(Vector2 hitPoint, Vector2 arrowDirection, GameObject shooter)
        {
            if (!IsShootableActive)
                return false;

            ropeCut = true;
            if(siege && siege.Active){siege.Unlock(slot);dropDurationSec=.9f;}
            if (ropeHitCollider)
                ropeHitCollider.enabled = false;
            if (raisedLeafCollider)
                raisedLeafCollider.enabled = false;
            HideRopeVisual();
            CombatEventBus.RaiseCombatSound(CombatSound.RopeSnap);
            if (dropDurationSec <= 0f)
                FinishDrop();
            return true;
        }

        private void HideRopeVisual()
        {
            if (!ropeVisual) return;
            if (transform.IsChildOf(ropeVisual.transform) ||
                (bridgeLeafPivot && bridgeLeafPivot.IsChildOf(ropeVisual.transform)))
            {
                if (ropeVisual.TryGetComponent(out SpriteRenderer renderer))
                    renderer.enabled = false;
            }
            else
            {
                ropeVisual.SetActive(false);
            }
        }

        private void Update()
        {
            if (ropeCut && !IsLowered)
                AdvanceDrop(Time.deltaTime);
        }

        private void AdvanceDrop(float deltaTime)
        {
            dropElapsed += deltaTime;
            if (dropElapsed >= dropDurationSec)
            {
                FinishDrop();
                return;
            }

            const float landing = 0.78f;
            float progress = dropElapsed / dropDurationSec;
            if (progress < landing)
            {
                float fall = progress / landing;
                SetLeafAngle(Mathf.Lerp(raisedAngleDeg, loweredAngleDeg, fall * fall));
            }
            else
            {
                float bounce = (progress - landing) / (1f - landing);
                float lift = (raisedAngleDeg - loweredAngleDeg) * 0.045f * Mathf.Sin(Mathf.PI * bounce);
                SetLeafAngle(loweredAngleDeg + lift);
            }
        }

        private void FinishDrop()
        {
            IsLowered = true;
            SetLeafAngle(loweredAngleDeg);
            if (raisedAirWallCollider)
                raisedAirWallCollider.enabled = false;
            if (walkableBridgeCollider)
                walkableBridgeCollider.enabled = true;
            CombatEventBus.RaiseCombatSound(GetBridgeDropSound());
            WaterShockwaveBus.RaiseHeavyImpact(0.32f, Vector2.down);
            CombatEventBus.RaiseToast(LocalizationService.IsEnglish
                ? "Drawbridge lowered · Passage open"
                : "吊桥已放下 · 通道开启");
        }

        private CombatSound GetBridgeDropSound()
        {
            string sceneName = gameObject.scene.name;
            return sceneName.StartsWith("Era1_") || sceneName.StartsWith("Era2_") ||
                   sceneName == "Gate2_Thermopylae_Sandbox"
                ? CombatSound.WoodBridgeDrop
                : CombatSound.IronBridgeDrop;
        }

        private void SetLeafAngle(float angle)
        {
            if (!bridgeLeafPivot)
                return;
            Vector3 euler = bridgeLeafPivot.localEulerAngles;
            euler.z = angle;
            bridgeLeafPivot.localEulerAngles = euler;
        }

        private void EnsureRaisedAirWall()
        {
            if (raisedAirWallCollider || !bridgeLeafPivot || !walkableBridgeCollider)
                return;

            Transform wallTransform = new GameObject("Raised Drawbridge Air Wall").transform;
            Transform bridgeRoot = transform.parent ? transform.parent : transform;
            wallTransform.SetParent(bridgeRoot, true);
            BoxCollider2D walkableBox = walkableBridgeCollider as BoxCollider2D;
            float width = Mathf.Max(0.5f, walkableBox ? walkableBox.size.x : walkableBridgeCollider.bounds.size.x);
            Vector3 localCenter = walkableBox
                ? (Vector3)walkableBox.offset + Vector3.right * (walkableBox.size.x * 0.5f)
                : bridgeLeafPivot.InverseTransformPoint(walkableBridgeCollider.bounds.center);
            Vector3 center = bridgeLeafPivot.TransformPoint(localCenter);
            center.y = bridgeLeafPivot.position.y + airWallHeight * 0.5f;
            wallTransform.position = center;
            wallTransform.rotation = Quaternion.identity;
            wallTransform.localScale = Vector3.one;

            BoxCollider2D wall = wallTransform.gameObject.AddComponent<BoxCollider2D>();
            wall.size = new Vector2(width, airWallHeight);
            int blockerLayer = LayerMask.NameToLayer("BridgeBlocker");
            int groundLayer = LayerMask.NameToLayer("Ground");
            wallTransform.gameObject.layer = blockerLayer >= 0 ? blockerLayer : groundLayer;
            raisedAirWallCollider = wall;
            raisedAirWallCollider.enabled = true;
        }
    }
}
