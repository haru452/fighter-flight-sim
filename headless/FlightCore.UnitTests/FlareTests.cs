using FlightCore.Combat;
using FlightCore.Dynamics;
using FlightCore.Math;
using Xunit;

namespace FlightCore.UnitTests
{
    public class FlareTests
    {
        private static readonly IrConfig C = new IrConfig();
        // No flare-to-flare variation, for the exact values below.
        private static readonly IrConfig Exact = new IrConfig
        {
            FlareIntensitySd = 0.0, FlareBurnSd = 0.0, FlareEjectSd = 0.0, FlareEjectDirSdRad = 0.0
        };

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
            Assert.Equal(0.75, Infrared.FlareIntensity(C, 0.05), 9); // peak 1.5 x the aircraft from behind
            Assert.Equal(1.5, Infrared.FlareIntensity(C, 1.0), 9);
            Assert.Equal(0.75, Infrared.FlareIntensity(C, 3.5), 9);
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
            for (int i = 0; i <= 100; i++) d.Step(true, t, 9.80665, 0.01); // pairs at 0, 0.3 (press) and 0.8 s
            Assert.Equal(6, d.Flares.Count);
            Assert.Equal(C.Flares - 6, d.Left);
        }

        [Fact]
        public void One_press_drops_two_pairs_0_3_s_apart()
        {
            var d = new FlareDispenser(C);
            d.Step(true, Target(), 9.80665, 0.01); // a single-step press
            Assert.Equal(2, d.Flares.Count);
            for (int i = 0; i < 29; i++) d.Step(false, Target(), 9.80665, 0.01); // t = 0.29 s
            Assert.Equal(2, d.Flares.Count);
            d.Step(false, Target(), 9.80665, 0.01); // t = 0.30 s: the second pair comes without holding
            Assert.Equal(4, d.Flares.Count);
            for (int i = 0; i < 100; i++) d.Step(false, Target(), 9.80665, 0.01);
            Assert.Equal(4, d.Flares.Count);
            Assert.Equal(C.Flares - 4, d.Left);
        }

        [Fact]
        public void Pair_goes_left_and_right_and_down()
        {
            var d = new FlareDispenser(Exact);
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
            Assert.Equal(C.Flares, dropped);
        }

        [Fact]
        public void Burnt_out_flares_are_removed()
        {
            var d = new FlareDispenser(C);
            d.Step(true, Target(), 9.80665, 0.01);
            for (int i = 0; i < 600; i++) d.Step(false, Target(), 9.80665, 0.01); // burn time at most 1.3 x 4 s
            Assert.Empty(d.Flares);
        }

        [Fact]
        public void Flares_vary_in_brightness_and_burn()
        {
            var d = new FlareDispenser(C, 7);
            d.Step(true, Target(), 0.0, 0.01);
            Flare a = d.Flares[0], b = d.Flares[1];
            Assert.NotEqual(a.IntensityScale, b.IntensityScale);
            Assert.NotEqual(a.BurnScale, b.BurnScale);
            Assert.Equal(a.IntensityScale * 1.5, Infrared.FlareIntensity(C, new Flare { AgeS = 1.0 * a.BurnScale,
                IntensityScale = a.IntensityScale, BurnScale = a.BurnScale }), 9);
            Assert.NotEqual(a.Id, b.Id);
        }

        [Fact]
        public void Same_seed_same_flares()
        {
            var d1 = new FlareDispenser(C, 3);
            var d2 = new FlareDispenser(C, 3);
            for (int i = 0; i < 120; i++)
            {
                d1.Step(true, Target(), 9.80665, 0.01);
                d2.Step(true, Target(), 9.80665, 0.01);
            }
            Assert.Equal(d1.Flares.Count, d2.Flares.Count);
            for (int i = 0; i < d1.Flares.Count; i++)
            {
                Assert.Equal(d1.Flares[i].IntensityScale, d2.Flares[i].IntensityScale);
                Assert.Equal(d1.Flares[i].PositionNed.Y, d2.Flares[i].PositionNed.Y);
            }
        }

        [Fact]
        public void Variation_stays_in_bounds()
        {
            var c = new IrConfig { Flares = 1000 };
            var d = new FlareDispenser(c, 11);
            for (int i = 0; i < 250; i++) d.Step(i % 40 == 0, Target(), 9.80665, 0.01); // 2.5 s: none burnt out
            Assert.Equal(26, d.Flares.Count); // 7 presses x 4, the last one's second pair still to come
            foreach (Flare f in d.Flares)
            {
                Assert.InRange(f.IntensityScale, 0.5, 1.5);
                Assert.InRange(f.BurnScale, 0.7, 1.3);
                Assert.False(double.IsNaN(f.VelocityNed.X + f.VelocityNed.Y + f.VelocityNed.Z));
            }
        }

        [Fact]
        public void Reset_refills_and_clears()
        {
            var d = new FlareDispenser(C);
            for (int i = 0; i < 60; i++) d.Step(true, Target(), 9.80665, 0.01);
            d.Reset();
            Assert.Empty(d.Flares);
            Assert.Equal(C.Flares, d.Left);
            d.Step(true, Target(), 9.80665, 0.01);
            Assert.Equal(2, d.Flares.Count); // the next press drops at once
            Assert.Equal(1, d.Flares[0].Id);    // numbering starts again
        }
    }
}
