using FlightCore.Control;
using NUnit.Framework;

namespace FlightSim.Tests
{
    public class AutopilotTargetsTests
    {
        private const double Deg = System.Math.PI / 180.0;

        [Test]
        public void Twelve_heading_steps_right_come_back_to_north()
        {
            var t = new AutopilotTargets(0.0, 3000.0, 150.0);
            for (int i = 0; i < 12; i++) t.StepHeading(+1);
            Assert.That(t.HeadingRad, Is.EqualTo(0.0).Within(1e-9));
        }

        [Test]
        public void Heading_step_left_from_north_wraps_to_330()
        {
            var t = new AutopilotTargets(0.0, 3000.0, 150.0);
            t.StepHeading(-1);
            Assert.That(t.HeadingRad, Is.EqualTo(330.0 * Deg).Within(1e-9));
        }

        [Test]
        public void Altitude_and_speed_steps()
        {
            var t = new AutopilotTargets(0.0, 3000.0, 150.0);
            t.StepAltitude(+1);
            t.StepSpeed(+1);
            Assert.That(t.AltitudeM, Is.EqualTo(3300.0).Within(1e-9));
            Assert.That(t.TasMps, Is.EqualTo(150.0 + 20.0 * 0.514444).Within(1e-9));
            t.StepSpeed(-1);
            t.StepAltitude(-1);
            Assert.That(t.AltitudeM, Is.EqualTo(3000.0).Within(1e-9));
            Assert.That(t.TasMps, Is.EqualTo(150.0).Within(1e-9));
        }

        [Test]
        public void Command_holds_the_targets()
        {
            var t = new AutopilotTargets(90.0 * Deg, 3000.0, 150.0);
            AutopilotCommand c = t.ToCommand();
            Assert.That(c.Mode, Is.EqualTo(AutopilotMode.Outer));
            Assert.That(c.HeadingRad, Is.EqualTo(90.0 * Deg).Within(1e-12));
            Assert.That(c.AltitudeM, Is.EqualTo(3000.0));
            Assert.That(c.TasMps, Is.EqualTo(150.0));
        }
    }
}
