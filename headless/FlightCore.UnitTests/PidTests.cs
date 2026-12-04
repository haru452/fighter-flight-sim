using FlightCore.Control;
using Xunit;

namespace FlightCore.UnitTests
{
    public class PidTests
    {
        [Fact]
        public void Proportional_only_output_is_kp_times_error()
        {
            Assert.Equal(3.0, new Pid(2, 0, 0, -10, 10).Update(1.5, 0.01), 12);
        }

        [Fact]
        public void Output_is_clamped_and_reports_saturation()
        {
            var pid = new Pid(100, 0, 0, -1, 1);
            Assert.Equal(1.0, pid.Update(1, 0.01), 12);
            Assert.True(pid.Saturated);
            Assert.Equal(-1.0, pid.Update(-1, 0.01), 12);
            Assert.True(pid.Saturated);
            pid.Update(0.001, 0.01);
            Assert.False(pid.Saturated);
        }

        [Fact]
        public void Integrator_stops_while_saturated()
        {
            var pid = new Pid(0, 10, 0, -1, 1);
            for (int i = 0; i < 1000; i++) pid.Update(1.0, 0.01); // 10 s of error 1 would integrate to 100 without a stop
            double after = pid.Update(-0.01, 0.01);
            Assert.True(after < 1.0, "integrator wound up: output " + after);
        }

        [Fact]
        public void Integrator_accumulates_ki_times_error_times_dt()
        {
            var pid = new Pid(0, 2, 0, -10, 10);
            pid.Update(1.0, 0.5);
            Assert.Equal(2.0, pid.Update(1.0, 0.5), 12); // 2 * (0.5 + 0.5)
        }

        [Fact]
        public void Derivative_uses_the_given_error_rate()
        {
            Assert.Equal(-1.5, new Pid(0, 0, 3, -10, 10).Update(0.0, -0.5, 0.01), 12);
        }

        [Fact]
        public void Reset_clears_integrators()
        {
            var pid = new Pid(0, 5, 0, -10, 10);
            for (int i = 0; i < 100; i++) pid.Update(1.0, 0.01);
            pid.Reset();
            Assert.Equal(0.0, pid.Update(0.0, 0.01), 12);
        }

        [Fact]
        public void Gain_change_takes_effect_on_next_update()
        {
            var pid = new Pid(2, 0, 0, -10, 10);
            double before = pid.Update(1.0, 0.01);
            pid.Kp = 4;
            Assert.Equal(2.0, before, 12);
            Assert.Equal(4.0, pid.Update(1.0, 0.01), 12);
        }
    }
}
