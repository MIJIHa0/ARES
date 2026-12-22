using System.Reflection;
using EpochOfWar.Combat;
using NUnit.Framework;

namespace EpochOfWar.Tests.EditMode
{
    public sealed class NotificationTimingTests
    {
        [Test]
        public void LevelToastsRemainVisibleForFiveSeconds()
        {
            FieldInfo duration = typeof(CombatHudController).GetField(
                "ToastDuration", BindingFlags.NonPublic | BindingFlags.Static);

            Assert.That(duration, Is.Not.Null);
            Assert.That(duration.GetRawConstantValue(), Is.EqualTo(5f));
        }
    }
}
