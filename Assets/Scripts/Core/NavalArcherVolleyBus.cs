using System;
using UnityEngine;

namespace EpochOfWar.Core
{
    public readonly struct NavalVolleyRequest
    {
        public readonly Vector2 Origin;
        public readonly bool FacingRight;
        public readonly Vector2 TargetGroundPos;
        public readonly int ArrowsPerShip;
        public readonly GameObject Source;
        public readonly string RangedWeaponId;
        public readonly bool HasExplicitTargetElevation;
        public readonly bool IsScheduledWave;
        public readonly System.Collections.Generic.HashSet<int> WaveTargets;

        public NavalVolleyRequest(Vector2 origin, bool facingRight, Vector2 targetGroundPos, int arrowsPerShip)
            : this(origin, facingRight, targetGroundPos, arrowsPerShip, null, null)
        {
        }

        public NavalVolleyRequest(Vector2 origin, bool facingRight, Vector2 targetGroundPos, int arrowsPerShip,
            GameObject source, string rangedWeaponId, bool explicitElevation = false, bool scheduledWave = false)
        {
            Origin = origin;
            FacingRight = facingRight;
            TargetGroundPos = targetGroundPos;
            ArrowsPerShip = arrowsPerShip;
            Source = source;
            RangedWeaponId = rangedWeaponId;
            HasExplicitTargetElevation = explicitElevation;
            IsScheduledWave = scheduledWave;
            // A scheduled E volley is one support attack. Keep a target set in every
            // build so the five arrows in a wave cannot stack on the same enemy.
            WaveTargets = scheduledWave
                ? new System.Collections.Generic.HashSet<int>() : null;
        }
    }

    public static class NavalArcherVolleyBus
    {
        public static event Action<NavalVolleyRequest> OnVolleyRequested;
        public static int TotalVolleysRequested { get; private set; }

        public static void RequestVolley(Vector2 origin, bool facingRight, Vector2 targetGroundPos, int arrowsPerShip = 5)
        {
            RequestVolley(origin, facingRight, targetGroundPos, null, null, arrowsPerShip);
        }

        public static void RequestVolley(Vector2 origin, bool facingRight, Vector2 targetGroundPos, GameObject source,
            string rangedWeaponId, int arrowsPerShip = 5, bool explicitElevation = false, bool scheduledWave = false)
        {
            TotalVolleysRequested++;
            OnVolleyRequested?.Invoke(new NavalVolleyRequest(origin, facingRight, targetGroundPos, arrowsPerShip,
                source, rangedWeaponId, explicitElevation, scheduledWave));
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            OnVolleyRequested = null;
            TotalVolleysRequested = 0;
        }
    }
}
