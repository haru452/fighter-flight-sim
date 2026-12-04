using FlightCore.Combat;
using Xunit;

namespace FlightCore.UnitTests
{
    /// <summary>
    /// Evasion statistics over 200 seeds (EvasionDrill: 150 m/s target at 3000 m, missile from 4 km, 4 G break 1.5 s
    /// before impact, one flare press = two pairs 0.3 s apart). The measure is survival: the missile does not end in
    /// Hit (the fuze kills 90 % of direct passes, so about 10 % survive anyway). Measured when written (200 seeds):
    /// flares 0.5-1 s before impact 80-95 % from behind, 93-100 % head-on; 1.25 s 45 % / 89 %; 0.3 s (too late)
    /// 10 % / 23 %; 1.5 s or earlier about 10 % (the seeker drops the slowing flares and keeps the target).
    /// </summary>
    public class EvasionTests
    {
        private const int Seeds = 200;

        private static double Survive(bool headOn, double flareTgoS)
        {
            return EvasionDrill.SurvivalFraction(headOn, 1.5, flareTgoS, Seeds);
        }

        [Fact]
        public void Without_flares_the_target_rarely_survives()
        {
            Assert.True(EvasionDrill.SurvivalFraction(false, -1, -1, Seeds) <= 0.2);
            Assert.True(Survive(false, -1) <= 0.2); // the 4 G break alone does not shake a 35 G missile
        }

        [Fact]
        public void Flares_in_the_window_mostly_work()
        {
            Assert.True(Survive(false, 1.0) >= 0.6, "rear " + Survive(false, 1.0));
            Assert.True(Survive(true, 1.0) >= 0.8, "head " + Survive(true, 1.0));
        }

        [Fact]
        public void Flares_too_late_do_not_work()
        {
            Assert.True(Survive(false, 0.3) <= 0.3);
        }

        [Fact]
        public void Flares_too_early_are_rejected()
        {
            Assert.True(Survive(false, 2.5) <= 0.2);
            Assert.True(Survive(true, 2.5) <= 0.2);
            Assert.True(Survive(false, 6.0) <= 0.2);
        }

        [Fact]
        public void Flares_work_better_head_on()
        {
            double rear = Survive(false, 1.25), head = Survive(true, 1.25);
            Assert.True(head >= rear + 0.2, "head " + head + ", rear " + rear);
        }

        [Fact]
        public void Flares_in_the_window_are_reported_as_decoying()
        {
            int decoyed = 0;
            for (ulong s = 1; s <= 10; s++) if (EvasionDrill.Run(false, 1.5, 1.0, s).Decoyed) decoyed++;
            Assert.True(decoyed >= 5);
            Assert.False(EvasionDrill.Run(false, -1, -1, 1).Decoyed);
        }

        [Fact]
        public void Same_seed_same_outcome_with_flares()
        {
            for (ulong s = 1; s <= 5; s++)
                Assert.Equal(EvasionDrill.Run(false, 1.5, 1.0, s).ClosestM, EvasionDrill.Run(false, 1.5, 1.0, s).ClosestM);
        }
    }
}
