using FlightCore.Combat;
using FlightCore.Dynamics;
using FlightCore.Math;
using Xunit;

namespace FlightCore.UnitTests
{
    public class FlareTests
    {
        private static readonly IrConfig C = new IrConfig();

        // Level, nose north, 150 m/s, 3000 m.
        private static AircraftState Target()
        {
            return new AircraftState
            {
                PositionNed = new Vec3(0, 0, -3000), Attitude = Quat.Identity, VelocityBody = new Vec3(150, 0, 0)
            };
        }

        [Fact]
        public void Aircraft_is_brightest_from_behind()
        {
            Vec3 tail = new Vec3(-1, 0, 0);
            Assert.Equal(1.0, Infrared.AircraftIntensity(C, tail, new Vec3(-1000, 0, 0)), 9);
            Assert.Equal(0.4, Infrared.AircraftIntensity(C, tail, new Vec3(0, 1000, 0)), 9);
            Assert.Equal(0.15, Infrared.AircraftIntensity(C, tail, new Vec3(1000, 0, 0)), 9);
            Assert.Equal(0.7, Infrared.AircraftIntensity(C, tail, new Vec3(-1000, 1000, 0)), 9);
        }

        [Fact]
        public void Flare_intensity_rises_holds_and_burns_out()
        {
            Assert.Equal(0.0, Infrared.FlareIntensity(C, 0.0), 9);
            Assert.Equal(1.0, Infrared.FlareIntensity(C, 0.05), 9);
            Assert.Equal(2.0, Infrared.FlareIntensity(C, 1.0), 9);
            Assert.Equal(1.0, Infrared.FlareIntensity(C, 3.5), 9);
            Assert.Equal(0.0, Infrared.FlareIntensity(C, 4.0), 9);
            Assert.Equal(0.0, Infrared.FlareIntensity(C, 9.0), 9);
        }

        [Fact]
        public void Flare_loses_half_its_speed_in_one_second()
        {
            var c = new IrConfig { FlareEjectDownMps = 0.0, FlareEjectSideMps = 0.0 };
            var d = new FlareDispenser(c);
            AircraftState t = Target();
            d.Step(true, t, 0.0, 0.01);
            for (int i = 0; i < 100; i++) d.Step(false, t, 0.0, 0.01);
            Assert.InRange(d.Flares[0].VelocityNed.Length / 150.0, 0.495, 0.505);
        }

        [Fact]
        public void Holding_drops_a_pair_every_half_second()
        {
            var d = new FlareDispenser(C);
            AircraftState t = Target();
            for (int i = 0; i <= 100; i++) d.Step(true, t, 9.80665, 0.01); // t = 0 .. 1.0 s
            Assert.Equal(6, d.Flares.Count);
            Assert.Equal(24, d.Left);
        }

        [Fact]
        public void Pair_goes_left_and_right_and_down()
        {
            var d = new FlareDispenser(C);
            d.Step(true, Target(), 0.0, 0.01);
            Assert.Equal(2, d.Flares.Count);
            Vec3 a = d.Flares[0].VelocityNed, b = d.Flares[1].VelocityNed;
            Assert.True(a.Y * b.Y < 0.0, "sideways " + a.Y + ", " + b.Y);
            Assert.True(a.Z > 0.0 && b.Z > 0.0);
        }

        [Fact]
        public void Dispenser_stops_at_zero()
        {
            var d = new FlareDispenser(C);
            int dropped = 0;
            for (int i = 0; i < 2000; i++)
            {
                int before = d.Left;
                d.Step(true, Target(), 9.80665, 0.01);
                dropped += before - d.Left;
            }
            Assert.Equal(0, d.Left);
            Assert.Equal(30, dropped);
        }

        [Fact]
        public void Burnt_out_flares_are_removed()
        {
            var d = new FlareDispenser(C);
            d.Step(true, Target(), 9.80665, 0.01);
            for (int i = 0; i < 410; i++) d.Step(false, Target(), 9.80665, 0.01);
            Assert.Empty(d.Flares);
        }

        [Fact]
        public void Reset_refills_and_clears()
        {
            var d = new FlareDispenser(C);
            for (int i = 0; i < 60; i++) d.Step(true, Target(), 9.80665, 0.01);
            d.Reset();
            Assert.Empty(d.Flares);
            Assert.Equal(30, d.Left);
            d.Step(true, Target(), 9.80665, 0.01);
            Assert.Equal(2, d.Flares.Count); // the next press drops at once
        }
    }
}
