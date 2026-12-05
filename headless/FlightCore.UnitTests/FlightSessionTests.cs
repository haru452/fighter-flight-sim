using FlightCore.Atmosphere;
using FlightCore.Dynamics;
using FlightCore.Session;
using Xunit;

namespace FlightCore.UnitTests
{
    public class FlightSessionTests
    {
        private static FlightSession NewSession()
        {
            return new FlightSession(TestData.F16(), new Isa1976(), 0.30, 150.0, 3000.0);
        }

        [Fact]
        public void Starts_trimmed_at_150_mps_and_3000_m()
        {
            FlightSession s = NewSession();
            FlightOutputs o = s.Sim.Outputs(s.TrimControls);
            Assert.Equal(150.0, o.Tas, 6);
            Assert.Equal(3000.0, o.AltitudeM, 6);
            Assert.Equal(0, s.StepCount);
        }

        [Fact]
        public void Advance_accumulates_frame_time_into_fixed_steps()
        {
            FlightSession s = NewSession();
            Assert.Equal(2, s.Advance(0.025));
            Assert.Equal(1, s.Advance(0.005));
            Assert.Equal(3, s.StepCount);
        }

        [Fact]
        public void Advance_runs_at_most_ten_steps_per_frame_and_drops_the_backlog()
        {
            FlightSession s = NewSession();
            Assert.Equal(10, s.Advance(1.0));
            Assert.Equal(0, s.Advance(0.0));
        }
    }
}
