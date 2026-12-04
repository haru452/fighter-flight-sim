using FlightCore.Dynamics;
using NUnit.Framework;

namespace FlightSim.Tests
{
    public class PitchTrimTests
    {
        private static readonly ControlInputs Start = new ControlInputs
        {
            Throttle = 0.17, ElevatorRad = -0.04, AileronRad = 0.0, RudderRad = 0.0
        };

        [Test]
        public void No_trim_input_keeps_the_start_trim()
        {
            var t = new PitchTrim(ratePerSecondRad: 0.01);
            t.Update(0.0, 1.0);
            Assert.That(t.Apply(Start).ElevatorRad, Is.EqualTo(Start.ElevatorRad));
            Assert.That(t.Apply(Start).Throttle, Is.EqualTo(Start.Throttle));
        }

        [Test]
        public void Nose_down_trim_makes_the_neutral_elevator_less_negative()
        {
            // Core convention: negative elevator = nose up, so trimming nose down adds a positive offset.
            var t = new PitchTrim(ratePerSecondRad: 0.01);
            t.Update(-1.0, 0.5);
            Assert.That(t.OffsetRad, Is.EqualTo(0.005).Within(1e-12));
            Assert.That(t.Apply(Start).ElevatorRad, Is.EqualTo(-0.035).Within(1e-12));
        }

        [Test]
        public void Nose_up_trim_makes_the_neutral_elevator_more_negative()
        {
            var t = new PitchTrim(ratePerSecondRad: 0.01);
            t.Update(1.0, 0.5);
            Assert.That(t.Apply(Start).ElevatorRad, Is.EqualTo(-0.045).Within(1e-12));
        }

        [Test]
        public void Trimmed_elevator_never_passes_the_surface_limit()
        {
            var t = new PitchTrim(ratePerSecondRad: 1.0);
            t.Update(1.0, 10.0);
            Assert.That(t.Apply(Start).ElevatorRad, Is.EqualTo(-ControlInputs.MaxElevatorRad).Within(1e-12));
            t.Update(-1.0, 100.0);
            Assert.That(t.Apply(Start).ElevatorRad, Is.EqualTo(ControlInputs.MaxElevatorRad).Within(1e-12));
        }

        [Test]
        public void Reset_returns_to_the_start_trim()
        {
            var t = new PitchTrim(ratePerSecondRad: 0.01);
            t.Update(1.0, 1.0);
            t.Reset();
            Assert.That(t.Apply(Start).ElevatorRad, Is.EqualTo(Start.ElevatorRad));
        }
    }
}
