using NUnit.Framework;

namespace FlightSim.Tests
{
    public class StickShapingTests
    {
        [Test]
        public void Key_press_ramps_the_stick_instead_of_jumping_to_full()
        {
            var s = new StickShaping(rampPerSecond: 2.0, returnPerSecond: 4.0, expo: 0.0, authority: 1.0);
            double first = s.Update(1.0, 1.0 / 60.0);
            Assert.That(first, Is.EqualTo(2.0 / 60.0).Within(1e-12));
            double v = first;
            for (int i = 1; i < 30; i++) v = s.Update(1.0, 1.0 / 60.0);
            Assert.That(v, Is.EqualTo(1.0).Within(1e-12)); // full after 0.5 s
        }

        [Test]
        public void Release_returns_to_centre_at_the_return_rate()
        {
            var s = new StickShaping(rampPerSecond: 100.0, returnPerSecond: 4.0, expo: 0.0, authority: 1.0);
            s.Update(1.0, 0.1);
            Assert.That(s.Update(0.0, 0.1), Is.EqualTo(0.6).Within(1e-12));
            Assert.That(s.Update(0.0, 0.2), Is.EqualTo(0.0).Within(1e-12)); // does not overshoot past centre
        }

        [Test]
        public void Expo_softens_small_inputs_and_keeps_full_input()
        {
            var s = new StickShaping(rampPerSecond: 1e9, returnPerSecond: 1e9, expo: 0.6, authority: 1.0);
            Assert.That(s.Update(0.2, 0.01), Is.EqualTo(0.4 * 0.2 + 0.6 * 0.008).Within(1e-12));
            Assert.That(s.Update(1.0, 0.01), Is.EqualTo(1.0).Within(1e-12));
            Assert.That(s.Update(-1.0, 0.01), Is.EqualTo(-1.0).Within(1e-12));
        }

        [Test]
        public void Authority_scales_the_full_deflection()
        {
            var s = new StickShaping(rampPerSecond: 1e9, returnPerSecond: 1e9, expo: 0.0, authority: 0.5);
            Assert.That(s.Update(1.0, 0.01), Is.EqualTo(0.5).Within(1e-12));
        }

        [Test]
        public void Reset_centres_the_stick()
        {
            var s = new StickShaping(rampPerSecond: 1e9, returnPerSecond: 1.0, expo: 0.0, authority: 1.0);
            s.Update(1.0, 0.01);
            s.Reset();
            Assert.That(s.Update(0.0, 0.01), Is.EqualTo(0.0));
        }
    }
}
