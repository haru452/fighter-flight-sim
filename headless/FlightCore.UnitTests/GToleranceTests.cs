using FlightCore.Math;
using FlightCore.Pilot;
using Xunit;

namespace FlightCore.UnitTests
{
    public class GToleranceTests
    {
        private const double Dt = 0.01;
        private static readonly double StartG = new GToleranceConfig().StrainStartG;

        // Holds nz for seconds; returns the time the stage first reached at least `stage`, or -1.
        private static double Hold(GTolerance g, double nz, double seconds, GStage stage = GStage.GLoc)
        {
            double first = -1.0;
            int n = (int)System.Math.Round(seconds / Dt);
            for (int i = 1; i <= n; i++)
            {
                g.Update(nz, Dt);
                if (first < 0.0 && g.Stage >= stage) first = i * Dt;
            }
            return first;
        }

        // Holds nz until the stage reaches `stage` (at most maxS); returns the time taken, or -1.
        private static double HoldUntil(GTolerance g, double nz, GStage stage, double maxS = 60.0)
        {
            int n = (int)System.Math.Round(maxS / Dt);
            for (int i = 1; i <= n; i++)
            {
                g.Update(nz, Dt);
                if (g.Stage >= stage) return i * Dt;
            }
            return -1.0;
        }

        // Holds nz while control is lost; returns how long it stayed lost.
        private static double ControlLostFor(GTolerance g, double nz)
        {
            double t = 0.0;
            while (g.ControlLost && t < 60.0)
            {
                g.Update(nz, Dt);
                t += Dt;
            }
            return t;
        }

        // 9 G from the start until the A-LOC begins; returns its length.
        private static double FirstAlocLength(GTolerance g)
        {
            Assert.True(HoldUntil(g, 9.0, GStage.ALoc) > 0.0);
            Assert.Equal(GStage.ALoc, g.Stage);
            return ControlLostFor(g, 9.0) + Dt; // the step that started it counts too
        }

        // Ramps from 1 G to nz over rampS, then holds; returns the time (from the start of the ramp) of the first GreyOut.
        private static double RampThenHold(double nz, double rampS)
        {
            var g = new GTolerance();
            int n = (int)System.Math.Round(rampS / Dt);
            for (int i = 1; i <= n; i++)
            {
                g.Update(1.0 + (nz - 1.0) * i / n, Dt);
                if (g.Stage >= GStage.GreyOut) return i * Dt;
            }
            double t = Hold(g, nz, 30.0, GStage.GreyOut);
            return t < 0.0 ? -1.0 : rampS + t;
        }

        [Fact]
        public void One_g_stays_normal()
        {
            var g = new GTolerance();
            Assert.Equal(-1.0, Hold(g, 1.0, 600.0, GStage.GreyOut));
            Assert.Equal(GStage.Normal, g.Stage);
            Assert.Equal(0.0, g.Dimming);
            Assert.False(g.ControlLost);
        }

        [Fact]
        public void Seven_g_never_greys_out()
        {
            Assert.Equal(-1.0, Hold(new GTolerance(), 7.0, 600.0, GStage.GreyOut));
        }

        [Fact]
        public void Nine_g_follows_the_agreed_timeline()
        {
            Assert.InRange(Hold(new GTolerance(), 9.0, 30.0, GStage.GreyOut), 9.5, 10.5);
            Assert.InRange(Hold(new GTolerance(), 9.0, 30.0, GStage.ALoc), 19.5, 20.5);
            Assert.InRange(Hold(new GTolerance(), 9.0, 30.0, GStage.GLoc), 24.5, 25.5);
        }

        [Fact]
        public void Ten_g_greys_out_in_about_4_s()
        {
            Assert.InRange(Hold(new GTolerance(), 10.0, 10.0, GStage.GreyOut), 3.5, 4.5);
        }

        [Fact]
        public void Faster_onset_dims_sooner()
        {
            double fast = RampThenHold(10.0, 0.5);
            double slow = RampThenHold(10.0, 5.0);
            Assert.True(fast > 0.0 && slow > 0.0);
            Assert.True(fast < slow, "fast " + fast + " slow " + slow);
        }

        [Fact]
        public void Aloc_takes_control_for_1_to_3_s()
        {
            var g = new GTolerance();
            Assert.True(HoldUntil(g, 9.0, GStage.ALoc) > 0.0);
            Assert.True(g.ControlLost);
            double lost = ControlLostFor(g, 9.0) + Dt;
            Assert.InRange(lost, 1.0 - 1e-9, 3.0 + Dt + 1e-9);
            Assert.Equal(GStage.BlackOut, g.Stage);
            Assert.False(g.ControlLost);
        }

        [Fact]
        public void Aloc_does_not_retrigger_until_strain_falls_below_black_out()
        {
            var g = new GTolerance();
            FirstAlocLength(g);
            double strain = g.Strain;
            Assert.True(strain >= 2.0);
            Assert.Equal(-1.0, Hold(g, StartG, 10.0, GStage.ALoc));
            Assert.Equal(strain, g.Strain, 9);
            Assert.Equal(GStage.BlackOut, g.Stage);
            Assert.False(g.ControlLost);
            int n = 0;
            while (g.Strain >= 1.8 && n++ < 10000) g.Update(1.0, Dt);
            Assert.True(HoldUntil(g, 9.0, GStage.ALoc, 10.0) > 0.0);
            Assert.Equal(GStage.ALoc, g.Stage);
        }

        [Fact]
        public void Same_seed_same_aloc_duration()
        {
            Assert.Equal(FirstAlocLength(new GTolerance(null, 7)), FirstAlocLength(new GTolerance(null, 7)), 9);
            double first = FirstAlocLength(new GTolerance(null, 1));
            bool differs = false;
            for (ulong s = 2; s <= 20; s++)
                if (System.Math.Abs(FirstAlocLength(new GTolerance(null, s)) - first) > 1e-6) differs = true;
            Assert.True(differs);
        }

        [Fact]
        public void Reset_restarts_the_random_sequence()
        {
            var g = new GTolerance(null, 3);
            double a = FirstAlocLength(g);
            g.Reset();
            Assert.Equal(a, FirstAlocLength(g), 9);
        }

        [Fact]
        public void Gloc_lasts_15_s_then_recovers()
        {
            var g = new GTolerance();
            Assert.True(HoldUntil(g, 9.0, GStage.GLoc) > 0.0);
            Assert.Equal(1.0, g.Dimming);
            Assert.True(g.ControlLost);
            Hold(g, 1.0, 14.9);
            Assert.Equal(GStage.GLoc, g.Stage);
            Hold(g, 1.0, 60.0);
            Assert.Equal(GStage.Normal, g.Stage);
            Assert.Equal(0.0, g.Dimming);
        }

        [Fact]
        public void A_big_step_goes_straight_to_gloc()
        {
            var g = new GTolerance();
            g.Update(15.0, 2.0);
            Assert.Equal(GStage.GLoc, g.Stage);
        }

        [Fact]
        public void Vision_narrows_in_grey_out_and_is_lost_in_black_out()
        {
            var nose = new Vec3(1.0, 0.0, 0.0);
            var behind = new Vec3(-1000.0, 0.0, 0.0);
            var side = new Vec3(0.0, 1000.0, 0.0);
            var ahead = new Vec3(1000.0, 0.0, 0.0);
            var g = new GTolerance();
            Assert.True(g.Sees(nose, behind));
            int n = 0;
            while (g.Strain < 1.7 && n++ < 100000) g.Update(9.0, Dt);
            Assert.Equal(GStage.GreyOut, g.Stage);
            Assert.True(g.VisionHalfAngleRad < System.Math.PI);
            Assert.False(g.Sees(nose, side));
            Assert.True(g.Sees(nose, ahead));
            HoldUntil(g, 9.0, GStage.BlackOut);
            Assert.Equal(0.0, g.VisionHalfAngleRad);
            Assert.False(g.Sees(nose, ahead));
        }

        [Fact]
        public void Sees_handles_zero_offset()
        {
            var g = new GTolerance();
            Assert.True(g.Sees(new Vec3(1.0, 0.0, 0.0), new Vec3(0.0, 0.0, 0.0)));
        }

        [Fact]
        public void Reset_returns_to_normal()
        {
            var g = new GTolerance();
            HoldUntil(g, 9.0, GStage.ALoc);
            g.Reset();
            Assert.Equal(0.0, g.Strain);
            Assert.Equal(GStage.Normal, g.Stage);
            Assert.Equal(0.0, g.Dimming);
            Assert.False(g.ControlLost);
            Assert.Equal(System.Math.PI, g.VisionHalfAngleRad);
        }
    }
}
