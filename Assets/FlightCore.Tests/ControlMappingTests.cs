using FlightCore.Dynamics;
using NUnit.Framework;

namespace FlightSim.Tests
{
    public class ControlMappingTests
    {
        private static readonly ControlInputs Trim = new ControlInputs
        {
            Throttle = 0.2, ElevatorRad = -0.03, AileronRad = 0.0, RudderRad = 0.0
        };

        [Test]
        public void Neutral_stick_holds_trim()
        {
            ControlInputs u = ControlMapping.Map(Trim, 0, 0, 0, 0.2);
            Assert.That(u.ElevatorRad, Is.EqualTo(Trim.ElevatorRad));
            Assert.That(u.AileronRad, Is.EqualTo(0.0));
            Assert.That(u.RudderRad, Is.EqualTo(0.0));
            Assert.That(u.Throttle, Is.EqualTo(0.2));
        }

        [Test]
        public void Pull_gives_negative_elevator_which_is_nose_up_in_the_core()
        {
            Assert.That(ControlMapping.Map(Trim, 0.5, 0, 0, 0.2).ElevatorRad, Is.LessThan(Trim.ElevatorRad));
        }

        [Test]
        public void Right_roll_and_right_yaw_give_negative_surfaces_as_in_the_core()
        {
            ControlInputs u = ControlMapping.Map(Trim, 0, 1, 1, 0.2);
            Assert.That(u.AileronRad, Is.EqualTo(-ControlInputs.MaxAileronRad).Within(1e-12));
            Assert.That(u.RudderRad, Is.EqualTo(-ControlInputs.MaxRudderRad).Within(1e-12));
        }

        [Test]
        public void Full_stick_stays_within_actuator_limits()
        {
            ControlInputs u = ControlMapping.Map(Trim, 1, -1, -1, 2.0);
            Assert.That(u.ElevatorRad, Is.EqualTo(-ControlInputs.MaxElevatorRad).Within(1e-12));
            Assert.That(u.Clamped().ElevatorRad, Is.EqualTo(u.ElevatorRad));
            Assert.That(u.Throttle, Is.EqualTo(1.0));
        }
    }
}
