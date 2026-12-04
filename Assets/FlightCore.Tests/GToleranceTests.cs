using NUnit.Framework;

namespace FlightSim.Tests
{
    public class GToleranceTests
    {
        private const double Dt = 0.01;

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

        // Ramps from 1 G to nz over rampS, then holds; returns the time (from the start of the ramp) of the first GreyOut.
        private static double RampThenHold(double nz, double rampS)
        {
            var g = new GTolerance(9.0);
            int n = (int)System.Math.Round(rampS / Dt);
            for (int i = 1; i <= n; i++)
            {
                g.Update(1.0 + (nz - 1.0) * i / n, Dt);
                if (g.Stage >= GStage.GreyOut) return i * Dt;
            }
            double t = Hold(g, nz, 30.0, GStage.GreyOut);
            return t < 0.0 ? -1.0 : rampS + t;
        }

        [Test]
        public void One_g_stays_normal()
        {
            var g = new GTolerance(9.0);
            Assert.That(Hold(g, 1.0, 600.0, GStage.GreyOut), Is.EqualTo(-1.0));
            Assert.That(g.Stage, Is.EqualTo(GStage.Normal));
            Assert.That(g.Dimming, Is.EqualTo(0.0));
        }

        [Test]
        public void Eight_g_for_60_s_does_not_black_out()
        {
            Assert.That(Hold(new GTolerance(9.0), 8.0, 60.0, GStage.BlackOut), Is.EqualTo(-1.0));
        }

        [Test]
        public void Ten_g_sustained_greys_out_then_loses_consciousness()
        {
            var g = new GTolerance(9.0);
            double greyOut = Hold(g, 10.0, 5.0, GStage.GreyOut);
            Assert.That(greyOut, Is.GreaterThan(0.0).And.LessThanOrEqualTo(5.0));
            Assert.That(g.Dimming, Is.GreaterThan(0.0));
            var g2 = new GTolerance(9.0);
            Assert.That(Hold(g2, 10.0, 15.0, GStage.GLoc), Is.GreaterThan(0.0));
            Assert.That(g2.Dimming, Is.EqualTo(1.0));
        }

        [Test]
        public void Faster_onset_dims_sooner()
        {
            double fast = RampThenHold(10.0, 0.5);
            double slow = RampThenHold(10.0, 5.0);
            Assert.That(fast, Is.GreaterThan(0.0));
            Assert.That(slow, Is.GreaterThan(0.0));
            Assert.That(fast, Is.LessThan(slow));
        }

        [Test]
        public void Gloc_lasts_at_least_12_s_then_recovers()
        {
            var g = new GTolerance(9.0);
            Assert.That(Hold(g, 10.0, 30.0, GStage.GLoc), Is.GreaterThan(0.0));
            Assert.That(g.Stage, Is.EqualTo(GStage.GLoc));
            Hold(g, 1.0, 12.0);
            Assert.That(g.Stage, Is.EqualTo(GStage.GLoc), "still unconscious 12 s after the G is gone");
            Hold(g, 1.0, 48.0);
            Assert.That(g.Stage, Is.EqualTo(GStage.Normal));
            Assert.That(g.Dimming, Is.EqualTo(0.0));
        }

        [Test]
        public void Reset_returns_to_normal()
        {
            var g = new GTolerance(9.0);
            Hold(g, 10.0, 20.0);
            g.Reset();
            Assert.That(g.Stage, Is.EqualTo(GStage.Normal));
            Assert.That(g.Dimming, Is.EqualTo(0.0));
        }
    }
}
