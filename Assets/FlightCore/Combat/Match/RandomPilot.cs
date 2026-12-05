using FlightCore.Control;

namespace FlightCore.Combat.Matches
{
    /// <summary>
    /// Wild orders drawn from its seed at every decision, for speed tests and as the "random policy" of the ML
    /// environment check: load factor -1 to 9 G, bank +-85 deg and speed 180 to 260 m/s (uniform), gun 20 %, one
    /// missile at an enemy still in (uniform) 5 % while missiles are left, flares 5 %.
    /// </summary>
    public sealed class RandomPilot : IPilot
    {
        private SeededRandom _rng = new SeededRandom(1);

        public void Reset(ulong seed)
        {
            _rng = new SeededRandom(seed);
        }

        public PilotOrders Decide(Match match, int self)
        {
            double nz = -1.0 + 10.0 * _rng.NextDouble();
            double bank = (2.0 * _rng.NextDouble() - 1.0) * 85.0 * Units.DegToRad;
            double speed = 180.0 + 80.0 * _rng.NextDouble();
            bool trigger = _rng.NextDouble() < 0.2;
            bool fire = _rng.NextDouble() < 0.05;
            bool flares = _rng.NextDouble() < 0.05;
            int target = -1;
            Combatant me = match.Combatants[self];
            if (fire && me.MissilesLeft > 0)
            {
                int enemies = 0;
                foreach (Combatant c in match.Combatants) if (c.Alive && c.Team != me.Team) enemies++;
                if (enemies > 0)
                {
                    int pick = (int)(_rng.NextDouble() * enemies);
                    if (pick >= enemies) pick = enemies - 1;
                    foreach (Combatant c in match.Combatants)
                    {
                        if (!c.Alive || c.Team == me.Team) continue;
                        if (pick-- == 0)
                        {
                            target = c.Index;
                            break;
                        }
                    }
                }
            }
            return new PilotOrders
            {
                Command = AutopilotCommand.InnerLoop(nz, bank, speed), Trigger = trigger, FireMissile = target >= 0,
                MissileTarget = target,
                Flares = flares
            };
        }
    }
}
