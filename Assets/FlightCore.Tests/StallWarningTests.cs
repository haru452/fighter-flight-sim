using FlightCore;
using NUnit.Framework;

namespace FlightSim.Tests
{
    public class StallWarningTests
    {
        private static double Deg(double d) => d * Units.DegToRad;

        [Test]
        public void Normal_alpha_is_not_a_stall()
        {
            var w = new StallWarning(stallAlphaDeg: 37.0, recoverAlphaDeg: 35.0);
            w.Update(Deg(3.8));
            Assert.That(w.IsStalled, Is.False);
        }

        [Test]
        public void Alpha_past_the_stall_angle_is_a_stall()
        {
            var w = new StallWarning(stallAlphaDeg: 37.0, recoverAlphaDeg: 35.0);
            w.Update(Deg(38.0));
            Assert.That(w.IsStalled, Is.True);
        }

        [Test]
        public void Warning_stays_on_until_alpha_drops_below_the_recover_angle()
        {
            var w = new StallWarning(stallAlphaDeg: 37.0, recoverAlphaDeg: 35.0);
            w.Update(Deg(38.0));
            w.Update(Deg(36.0));
            Assert.That(w.IsStalled, Is.True, "between the two angles the warning must not flicker off");
            w.Update(Deg(34.0));
            Assert.That(w.IsStalled, Is.False);
        }

        [Test]
        public void Between_the_angles_without_a_stall_first_stays_off()
        {
            var w = new StallWarning(stallAlphaDeg: 37.0, recoverAlphaDeg: 35.0);
            w.Update(Deg(36.0));
            Assert.That(w.IsStalled, Is.False);
        }
    }
}
