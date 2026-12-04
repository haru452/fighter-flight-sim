using NUnit.Framework;

namespace FlightSim.Tests
{
    public class LowSpeedWarningTests
    {
        private const double Kt = 0.514444; // m/s per kt

        [Test]
        public void Start_speed_is_not_low()
        {
            var w = new LowSpeedWarning(lowCasKt: 140.0, clearCasKt: 150.0);
            w.Update(150.0); // m/s, the start speed
            Assert.That(w.IsLow, Is.False);
        }

        [Test]
        public void Below_the_low_speed_is_low()
        {
            var w = new LowSpeedWarning(lowCasKt: 140.0, clearCasKt: 150.0);
            w.Update(135.0 * Kt);
            Assert.That(w.IsLow, Is.True);
        }

        [Test]
        public void Warning_stays_on_until_speed_is_above_the_clear_speed()
        {
            var w = new LowSpeedWarning(lowCasKt: 140.0, clearCasKt: 150.0);
            w.Update(135.0 * Kt);
            w.Update(145.0 * Kt);
            Assert.That(w.IsLow, Is.True, "between the two speeds the warning must not flicker off");
            w.Update(155.0 * Kt);
            Assert.That(w.IsLow, Is.False);
        }

        [Test]
        public void Between_the_speeds_without_going_low_first_stays_off()
        {
            var w = new LowSpeedWarning(lowCasKt: 140.0, clearCasKt: 150.0);
            w.Update(145.0 * Kt);
            Assert.That(w.IsLow, Is.False);
        }
    }
}
