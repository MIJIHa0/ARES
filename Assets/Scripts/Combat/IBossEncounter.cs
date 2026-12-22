#nullable disable

namespace EpochOfWar.Combat
{
    /// <summary>
    /// Unified contract for dedicated Era Boss controllers (St. Romanus Constantine XI,
    /// Waterloo Marshal Ney, and future bosses) so BossIntroDirector and CombatHudController
    /// drive cinematic intros, boss HP bars, phase badges, and victory spoils seamlessly.
    /// </summary>
    public interface IBossEncounter
    {
        string BossId { get; }
        string BossNameLocalizationKey { get; }
        bool IsActive { get; }
        bool IsAlive { get; }
        int CurrentHp { get; }
        int MaxHp { get; }
        int CurrentPhase { get; }
        void SetIntroPlaying(bool playing);
        void PlayIntroPreBeat();
        void PlayIntroRoar();
        void PlayIntroHoldBeat();
        void ActivateBossFight();
    }
}
