using FlightCore.Aircraft;
using FlightCore.Atmosphere;
using FlightCore.Dynamics;
using FlightCore.Math;
using Xunit;

namespace FlightCore.UnitTests
{
    public class F16EngineTests
    {
        private static readonly F16Engine Engine = new F16Engine(StevensLewisCheckCase.LoadData());

        private static ForceMoment Thrust(double power, double altFt, double mach, out FlightFlags flags)
        {
            var s = new AircraftState();
            s.Attitude = Quat.Identity;
            s.PositionNed = new Vec3(0, 0, -altFt * Units.FtToM);
            s.VelocityBody = new Vec3(mach * 300.0, 0, 0);
            s.PowerLevel = power;
            var air = new AirData { Density = 1.0, SpeedOfSound = 300.0, Temperature = 250.0, Pressure = 70000.0 };
            flags = new FlightFlags();
            return Engine.Compute(s, new ControlInputs(), air, ref flags);
        }

        [Fact]
        public void Tgear_maps_throttle_to_commanded_power()
        {
            Assert.Equal(0.0, F16Engine.CommandedPower(0.0), 12);
            Assert.Equal(64.94 * 0.5, F16Engine.CommandedPower(0.5), 12);
            Assert.Equal(64.94 * 0.77, F16Engine.CommandedPower(0.77), 12);   // ~50, idle..mil
            Assert.Equal(217.38 * 0.9 - 117.38, F16Engine.CommandedPower(0.9), 12);
            Assert.Equal(100.0, F16Engine.CommandedPower(1.0), 12);
        }

        [Fact]
        public void PowerLevelRate_follows_book_pdot_branches()
        {
            // Both afterburner: target = command, 1/tau = 5.
            Assert.Equal(5.0 * (78.262 - 90.0), F16Engine.PowerLevelRate(90.0, 0.9), 9);
            // Not afterburner -> afterburner command: target 60, rtau(60 - p).
            Assert.Equal(1.0 * (60.0 - 40.0), F16Engine.PowerLevelRate(40.0, 1.0), 9);          // dp 20 <= 25
            Assert.Equal((1.9 - 0.036 * 30.0) * 30.0, F16Engine.PowerLevelRate(30.0, 1.0), 9); // dp 30
            Assert.Equal(0.1 * 60.0, F16Engine.PowerLevelRate(0.0, 1.0), 9);                   // dp 60 >= 50
            // Afterburner -> below: target 40, 1/tau = 5.
            Assert.Equal(5.0 * (40.0 - 70.0), F16Engine.PowerLevelRate(70.0, 0.2), 9);
            // Both below: target = command, rtau(dp).
            Assert.Equal(1.0 * (64.94 * 0.5 - 10.0), F16Engine.PowerLevelRate(10.0, 0.5), 9);
            Assert.Equal(1.0 * (0.0 - 40.0), F16Engine.PowerLevelRate(40.0, 0.0), 9);          // dp negative -> 1.0
        }

        [Fact]
        public void PowerLevelRate_clamps_throttle()
        {
            Assert.Equal(F16Engine.PowerLevelRate(50.0, 1.0), F16Engine.PowerLevelRate(50.0, 3.0), 12);
            Assert.Equal(F16Engine.PowerLevelRate(50.0, 0.0), F16Engine.PowerLevelRate(50.0, double.NaN), 12);
        }

        [Theory]
        [InlineData(0.0, 25.0)]       // idle table at 10,000 ft, Mach 0.4
        [InlineData(25.0, 4668.5)]    // idle + (mil - idle) * 0.5
        [InlineData(50.0, 9312.0)]    // mil
        [InlineData(75.0, 13086.0)]   // mil + (max - mil) * 0.5
        [InlineData(100.0, 16860.0)]  // max
        public void Thrust_blends_idle_mil_max_along_body_x(double power, double lbf)
        {
            FlightFlags f;
            ForceMoment fm = Thrust(power, 10000.0, 0.4, out f);
            Assert.Equal(lbf * Units.LbfToN, fm.Force.X, 6);
            Assert.Equal(0.0, fm.Force.Y);
            Assert.Equal(0.0, fm.Force.Z);
            Assert.Equal(0.0, fm.Moment.Length);
            Assert.False(f.EngineOutOfRange);
        }

        [Fact]
        public void Thrust_interpolates_between_table_points()
        {
            FlightFlags f;
            // 15,000 ft, Mach 0.3, power 50: mil table bilinear of (9150, 9312; 6313, 6610) at the midpoint.
            double expected = 0.25 * (9150 + 9312 + 6313 + 6610);
            Assert.Equal(expected * Units.LbfToN, Thrust(50.0, 15000.0, 0.3, out f).Force.X, 6);
        }

        [Fact]
        public void Outside_thrust_table_clamps_and_flags()
        {
            FlightFlags f;
            ForceMoment hi = Thrust(50.0, 10000.0, 1.4, out f);
            Assert.True(f.EngineOutOfRange);
            Assert.Equal(9848.0 * Units.LbfToN, hi.Force.X, 6);
            Thrust(50.0, 60000.0, 0.4, out f);
            Assert.True(f.EngineOutOfRange);
            ForceMoment p = Thrust(120.0, 10000.0, 0.4, out f);
            Assert.True(f.EngineOutOfRange);
            Assert.Equal(16860.0 * Units.LbfToN, p.Force.X, 6);
            Assert.False(f.AeroOutOfRange);
            // below sea level: the thrust table itself clamps to 0 ft and flags (not only the atmosphere)
            double sl = Thrust(50.0, 0.0, 0.4, out f).Force.X;
            Assert.False(f.EngineOutOfRange);
            ForceMoment low = Thrust(50.0, -500.0, 0.4, out f);
            Assert.True(f.EngineOutOfRange);
            Assert.Equal(sl, low.Force.X, 9);
        }

        [Fact]
        public void Zero_speed_of_sound_gives_finite_thrust()
        {
            var s = new AircraftState { Attitude = Quat.Identity, VelocityBody = new Vec3(0, 0, 0), PowerLevel = 50.0 };
            var flags = new FlightFlags();
            ForceMoment fm = Engine.Compute(s, new ControlInputs(), new AirData(), ref flags);
            Assert.True(double.IsFinite(fm.Force.X));
        }
    }
}
