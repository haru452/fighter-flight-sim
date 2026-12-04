using FlightCore.Combat;
using Xunit;

namespace FlightCore.UnitTests
{
    /// <summary>
    /// Evasion statistics over 200 seeds (EvasionDrill: 150 m/s target at 3000 m, missile from 4 km). Probed values
    /// (50 seeds) when these were written: straight 0 %, 4 G break alone 0 %, break 1.5 s + flares 1.5 s before
    /// impact 100 % (rear) with a mean miss of 31 m, flares 8 s before impact 0 % from behind (they burn out and the
    /// seeker reacquires) but 100 % head-on (the target is dim from the front).
    /// </summary>
    public class EvasionTests
    {
        private const int Seeds = 200;

        [Fact]
        public void Straight_target_is_mostly_hit()
        {
            Assert.True(EvasionDrill.MissFraction(false, -1, -1, Seeds) <= 0.2);
        }

        [Fact]
        public void Break_alone_does_not_shake_the_missile()
        {
            // A 4 G target cannot out-turn a 35 G missile: the break alone is not enough (physics, not a defect).
            Assert.True(EvasionDrill.MissFraction(false, 1.5, -1, Seeds) <= 0.2);
        }

        [Fact]
        public void Break_with_late_flares_misses_much_more()
        {
            double breakOnly = EvasionDrill.MissFraction(false, 1.5, -1, Seeds);
            double withFlares = EvasionDrill.MissFraction(false, 1.5, 1.5, Seeds);
            Assert.True(withFlares >= breakOnly + 0.3, breakOnly + " -> " + withFlares);
        }

        [Fact]
        public void Early_flares_work_worse_than_late()
        {
            double late = EvasionDrill.MissFraction(false, 1.5, 1.5, Seeds);
            double early = EvasionDrill.MissFraction(false, 1.5, 8.0, Seeds);
            Assert.True(early <= late - 0.3, "early " + early + ", late " + late);
        }

        [Fact]
        public void Flares_work_better_head_on()
        {
            double rear = EvasionDrill.MissFraction(false, 1.5, 8.0, Seeds);
            double head = EvasionDrill.MissFraction(true, 1.5, 8.0, Seeds);
            Assert.True(head >= rear + 0.3, "head " + head + ", rear " + rear);
        }

        [Fact]
        public void Late_flares_are_reported_as_decoying()
        {
            Assert.True(EvasionDrill.Run(false, 1.5, 1.5, 1).Decoyed);
            Assert.False(EvasionDrill.Run(false, -1, -1, 1).Decoyed);
        }

        [Fact]
        public void Same_seed_same_outcome_with_flares()
        {
            for (ulong s = 1; s <= 5; s++)
                Assert.Equal(EvasionDrill.Run(false, 1.5, 1.5, s).ClosestM, EvasionDrill.Run(false, 1.5, 1.5, s).ClosestM);
        }
    }
}
