using System;
using FlightCore.Atmosphere;
using FlightCore.Combat;
using FlightCore.Combat.Matches;
using FlightCore.Control;
using FlightCore.Math;
using FlightCore.Pilot;
using Xunit;

namespace FlightCore.UnitTests
{
    public class MatchTests
    {
        private const double Deg = System.Math.PI / 180.0;

        /// <summary>Gives the orders a function returns; counts the calls.</summary>
        private sealed class ScriptPilot : IPilot
        {
            private readonly Func<Match, int, PilotOrders> _f;
            public ScriptPilot(Func<Match, int, PilotOrders> f) { _f = f; }
            public int Calls;
            public void Reset(ulong seed) { Calls = 0; }
            public PilotOrders Decide(Match match, int self) { Calls++; return _f(match, self); }
        }

        private static MatchConfig Config()
        {
            return new MatchConfig
            {
                AltitudeJitterM = 0.0, SpeedJitterMps = 0.0, HeadingJitterRad = 0.0, PositionJitterM = 0.0
            };
        }

        private static Match NewMatch(MatchConfig c, params IPilot[] first)
        {
            var pilots = new IPilot[6];
            for (int i = 0; i < 6; i++) pilots[i] = i < first.Length && first[i] != null ? first[i] : new StraightPilot();
            return new Match(TestData.F16(), new Isa1976(), c, pilots);
        }

        private static PilotOrders Orders(AutopilotCommand cmd, bool trigger = false)
        {
            return new PilotOrders { Command = cmd, Trigger = trigger, MissileTarget = -1 };
        }

        // Holds the start heading, altitude and speed and fires the gun.
        private static ScriptPilot Shooter()
        {
            return new ScriptPilot((m, i) => Orders(
                AutopilotCommand.Hold(m.StartPoses[i].HeadingRad, -m.StartPoses[i].PositionNed.Z, m.StartPoses[i].SpeedMps),
                true));
        }

        private static void Place(Match m, int k, Vec3 pos, double heading)
        {
            m.Combatants[k].Session.Restart(pos, heading);
        }

        private static Vec3 Pos(Match m, int k)
        {
            return m.Combatants[k].Session.Sim.State.PositionNed;
        }

        private static void Run(Match m, double seconds)
        {
            int n = (int)System.Math.Round(seconds / 0.01);
            for (int i = 0; i < n; i++) m.Step();
        }

        [Fact]
        public void Straight_pilots_run_to_a_draw_at_180_s()
        {
            Match m = NewMatch(Config());
            m.RunToEnd();
            Assert.Equal(MatchOutcome.Draw, m.Outcome);
            Assert.Equal(180.0, m.TimeS, 6);
            foreach (Combatant c in m.Combatants) Assert.True(c.Alive);
        }

        [Fact]
        public void Ten_gun_hits_remove_an_aircraft()
        {
            Match m = NewMatch(Config(), Shooter());
            Place(m, 3, Pos(m, 0) + new Vec3(400, 0, 0), 0.0);
            Run(m, 2.0);
            Combatant t = m.Combatants[3];
            Assert.False(t.Alive);
            Assert.Equal(Removal.Gun, t.Record.Removal);
            Assert.Equal(0, t.Record.KillerIndex);
            Assert.Equal(10, t.GunHitsTaken); // no more hits count once it is out
            Assert.Equal(1, m.Combatants[0].Record.Kills);
            Assert.Equal(0, m.Combatants[0].Record.TeamKills);
        }

        [Fact]
        public void Friendly_rounds_count_as_team_kills()
        {
            Match m = NewMatch(Config(), Shooter());
            Place(m, 1, Pos(m, 0) + new Vec3(400, 0, 0), 0.0);
            Run(m, 2.0);
            Assert.Equal(Removal.Gun, m.Combatants[1].Record.Removal);
            Assert.Equal(1, m.Combatants[0].Record.TeamKills);
            Assert.Equal(0, m.Combatants[0].Record.Kills);
        }

        [Fact]
        public void Removed_aircraft_is_not_hit_but_its_rounds_still_count()
        {
            // Red 3 faces blue 0 head-on 900 m away and fires for 0.2 s, then crashes; its rounds fly on.
            var shooter = new ScriptPilot((mm, i) => Orders(AutopilotCommand.Hold(System.Math.PI, 3000.0, 230.0), true));
            Match m = NewMatch(Config(), null, null, null, shooter);
            Place(m, 3, Pos(m, 0) + new Vec3(900, 0, 0), System.Math.PI);
            Run(m, 0.2);
            Vec3 p = Pos(m, 3);
            Place(m, 3, new Vec3(p.X, p.Y, 1.0), System.Math.PI);
            m.Step();
            Assert.Equal(Removal.Crash, m.Combatants[3].Record.Removal);
            Vec3 frozen = Pos(m, 3);
            Run(m, 1.0);
            Assert.Equal(frozen.X, Pos(m, 3).X);
            Assert.True(m.Combatants[0].GunHitsTaken > 0);
        }

        [Fact]
        public void Crash_and_out_of_arena_remove()
        {
            Match m = NewMatch(Config());
            Place(m, 3, new Vec3(10000, 0, 1.0), System.Math.PI);
            Place(m, 4, new Vec3(41000, 0, -3000), System.Math.PI);
            Place(m, 5, new Vec3(10000, 0, -16000), System.Math.PI);
            m.Step();
            Assert.Equal(Removal.Crash, m.Combatants[3].Record.Removal);
            Assert.Equal(Removal.OutOfArena, m.Combatants[4].Record.Removal);
            Assert.Equal(Removal.OutOfArena, m.Combatants[5].Record.Removal);
            Assert.Equal(-1, m.Combatants[3].Record.KillerIndex);
        }

        [Fact]
        public void Last_aircraft_of_both_teams_lost_in_one_step_is_a_draw()
        {
            Match m = NewMatch(Config());
            foreach (int k in new[] { 1, 2, 4, 5 }) Place(m, k, new Vec3(0, 3000 * k, 1.0), 0.0);
            m.Step();
            Assert.Equal(MatchOutcome.Running, m.Outcome);
            Place(m, 0, new Vec3(0, 0, 1.0), 0.0);
            Place(m, 3, new Vec3(0, 1000, 1.0), 0.0);
            m.Step();
            Assert.Equal(MatchOutcome.Draw, m.Outcome);
        }

        [Fact]
        public void Losing_a_whole_team_ends_the_match()
        {
            Match m = NewMatch(Config());
            foreach (int k in new[] { 3, 4, 5 }) Place(m, k, new Vec3(0, 3000 * k, 1.0), 0.0);
            m.Step();
            Assert.Equal(MatchOutcome.BlueWin, m.Outcome);
            double t = m.TimeS;
            m.Step();
            Assert.Equal(t, m.TimeS);
        }

        [Fact]
        public void Aloc_keeps_the_last_command_and_holds_fire()
        {
            MatchConfig c = Config();
            c.Pilot = new GToleranceConfig { StrainStartG = 3.0 }; // reach A-LOC within seconds
            c.Gun = new GunConfig { Rounds = 100000 };
            var pull = new ScriptPilot((mm, i) => Orders(AutopilotCommand.InnerLoop(9.0, 60.0 * Deg, 230.0), true));
            Match m = NewMatch(c, pull);
            Combatant me = m.Combatants[0];
            int n = 0;
            while (me.Pilot.Stage != GStage.ALoc && n++ < 6000) m.Step();
            Assert.Equal(GStage.ALoc, me.Pilot.Stage);
            int calls = pull.Calls, rounds = me.Gun.RoundsLeft;
            m.Step(); // the first A-LOC step: no more rounds from here
            rounds = me.Gun.RoundsLeft;
            n = 0;
            while (me.Pilot.Stage == GStage.ALoc && n++ < 400)
            {
                m.Step();
                if (me.Pilot.Stage != GStage.ALoc) break;
                Assert.Equal(9.0, me.Session.Command.Nz);
                Assert.Equal(rounds, me.Gun.RoundsLeft);
            }
            Assert.Equal(calls, pull.Calls);
        }

        [Fact]
        public void Gloc_ai_lets_go_and_wakes_up()
        {
            var pull = new ScriptPilot((mm, i) => Orders(AutopilotCommand.InnerLoop(9.0, 60.0 * Deg, 230.0)));
            Match m = NewMatch(Config(), pull);
            Combatant me = m.Combatants[0];
            me.Pilot.Update(15.0, 2.0);
            Assert.Equal(GStage.GLoc, me.Pilot.Stage);
            m.Step();
            Assert.Equal(AutopilotMode.Inner, me.Session.Command.Mode);
            Assert.Equal(1.0, me.Session.Command.Nz);
            int n = 0;
            while (me.Pilot.Stage == GStage.GLoc && n++ < 3000) m.Step();
            Assert.InRange(m.TimeS, 15.0, 20.0);
        }

        [Fact]
        public void Unmanned_aircraft_never_lose_control()
        {
            MatchConfig c = Config();
            c.Manned = new[] { false, true, true, true, true, true };
            var pull = new ScriptPilot((mm, i) => Orders(AutopilotCommand.InnerLoop(9.0, 30.0 * Deg, 230.0)));
            Match m = NewMatch(c, pull);
            Assert.Null(m.Combatants[0].Pilot);
            Run(m, 10.0);
            Assert.Equal(20, pull.Calls);
        }
    
        [Fact]
        public void Orders_without_a_missile_order_fire_nothing()
        {
            // A pilot that sets only the command: no missile may leave (the default must not mean "aircraft 0").
            var lazy = new ScriptPilot((mm, i) => new PilotOrders { Command = AutopilotCommand.Hold(System.Math.PI, 3000.0, 230.0) });
            Match m = NewMatch(Config(), null, null, null, lazy, lazy, lazy);
            Run(m, 2.0);
            Assert.Empty(m.Missiles);
        }

        // Blue 0 fires a guided missile at red 3, 3 km ahead on the same heading; blue 1 flies 600 m ahead in its path.
        private static Missile MissileThroughWingman(bool hitFriends)
        {
            MatchConfig c = Config();
            c.MissilesHitFriends = hitFriends;
            var fire = new ScriptPilot((mm, i) => new PilotOrders
            {
                Command = AutopilotCommand.Hold(0.0, 3000.0, 230.0), FireMissile = mm.TimeS < 0.1, MissileTarget = 3
            });
            Match m = NewMatch(c, fire);
            Place(m, 3, Pos(m, 0) + new Vec3(3000, 0, 0), 0.0);
            Place(m, 1, Pos(m, 0) + new Vec3(600, 0, 0), 0.0);
            Run(m, 3.0);
            Assert.Single(m.Missiles);
            return m.Missiles[0];
        }

        [Fact]
        public void Missiles_hit_friends_by_default()
        {
            Assert.True(new MatchConfig().MissilesHitFriends);
            Assert.Equal(1, MissileThroughWingman(true).FuzedIndex);
        }

        [Fact]
        public void Missiles_can_be_set_to_ignore_friends()
        {
            Assert.NotEqual(1, MissileThroughWingman(false).FuzedIndex);
        }
}
}
