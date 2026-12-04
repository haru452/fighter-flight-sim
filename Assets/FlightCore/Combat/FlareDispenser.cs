using System.Collections.Generic;
using FlightCore.Dynamics;
using FlightCore.Math;

namespace FlightCore.Combat
{
    /// <summary>A flare in the air.</summary>
    public struct Flare
    {
        public Vec3 PositionNed;
        public Vec3 VelocityNed;
        public double AgeS;
    }

    /// <summary>
    /// The target's flares (IrConfig): a press drops a pair at once, holding drops another pair every salvo interval.
    /// Each step moves the flares already out (drag, gravity), removes burnt-out ones, then drops new ones at the
    /// aircraft with its velocity plus the ejection (down, and to opposite sides for the two of a pair).
    /// </summary>
    public sealed class FlareDispenser
    {
        private readonly IrConfig _c;
        private readonly List<Flare> _flares = new List<Flare>();
        private bool _wasHeld;
        private double _sinceSalvoS;

        public FlareDispenser(IrConfig config)
        {
            _c = config;
            Left = config.Flares;
        }

        public int Left { get; private set; }
        public IReadOnlyList<Flare> Flares { get { return _flares; } }

        public void Step(bool held, in AircraftState aircraft, double gravity, double dt)
        {
            double slow = System.Math.Exp(-dt / _c.FlareDragTauS);
            var g = new Vec3(0.0, 0.0, gravity);
            for (int i = _flares.Count - 1; i >= 0; i--)
            {
                Flare f = _flares[i];
                Vec3 v0 = f.VelocityNed;
                f.VelocityNed = v0 * slow + g * dt;
                f.PositionNed = f.PositionNed + (v0 + f.VelocityNed) * (0.5 * dt);
                f.AgeS += dt;
                if (f.AgeS >= _c.FlareBurnOutS - 1e-9) _flares.RemoveAt(i);
                else _flares[i] = f;
            }

            if (held)
            {
                if (!_wasHeld)
                {
                    _sinceSalvoS = 0.0;
                    Salvo(aircraft);
                }
                else
                {
                    _sinceSalvoS += dt;
                    if (_sinceSalvoS >= _c.SalvoIntervalS - 1e-9)
                    {
                        _sinceSalvoS -= _c.SalvoIntervalS;
                        Salvo(aircraft);
                    }
                }
            }
            _wasHeld = held;
        }

        public void Reset()
        {
            _flares.Clear();
            Left = _c.Flares;
            _wasHeld = false;
            _sinceSalvoS = 0.0;
        }

        private void Salvo(in AircraftState a)
        {
            Vec3 vel = a.Attitude.RotateBodyToEarth(a.VelocityBody);
            for (int k = 0; k < _c.FlaresPerSalvo && Left > 0; k++)
            {
                double side = k % 2 == 0 ? _c.FlareEjectSideMps : -_c.FlareEjectSideMps;
                Vec3 eject = a.Attitude.RotateBodyToEarth(new Vec3(0.0, side, _c.FlareEjectDownMps));
                _flares.Add(new Flare { PositionNed = a.PositionNed, VelocityNed = vel + eject, AgeS = 0.0 });
                Left--;
            }
        }
    }
}
