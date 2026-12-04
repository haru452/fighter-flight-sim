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
        /// <summary>Number from the dispenser, from 1 (the seeker remembers rejected flares by it).</summary>
        public int Id;
        /// <summary>This flare's brightness and burn time against the nominal ones.</summary>
        public double IntensityScale;
        public double BurnScale;
    }

    /// <summary>
    /// The target's flares (IrConfig): a press drops a pair at once and the rest of its pairs (PairsPerPress) every
    /// PressPairIntervalS, held or not; holding on drops another pair every SalvoIntervalS after that.
    /// Each step moves the flares already out (drag, gravity), removes burnt-out ones, then drops new ones at the
    /// aircraft with its velocity plus the ejection (down, and to opposite sides for the two of a pair), each with
    /// its own brightness, burn time and ejection drawn from the dispenser's seed (IrConfig variation).
    /// </summary>
    public sealed class FlareDispenser
    {
        private readonly IrConfig _c;
        private readonly List<Flare> _flares = new List<Flare>();
        private readonly SeededRandom _rng;
        private int _nextId;
        private bool _wasHeld;
        private double _sinceSalvoS;
        private int _pendingPairs; // pairs of the current press still to come

        public FlareDispenser(IrConfig config, ulong seed = 1)
        {
            _c = config;
            _rng = new SeededRandom(seed);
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
                if (f.AgeS >= _c.FlareBurnOutS * f.BurnScale - 1e-9) _flares.RemoveAt(i);
                else _flares[i] = f;
            }

            if (held && !_wasHeld)
            {
                _sinceSalvoS = 0.0;
                _pendingPairs = _c.PairsPerPress - 1;
                Salvo(aircraft);
            }
            else
            {
                _sinceSalvoS += dt;
                if (_pendingPairs > 0)
                {
                    if (_sinceSalvoS >= _c.PressPairIntervalS - 1e-9)
                    {
                        _sinceSalvoS -= _c.PressPairIntervalS;
                        _pendingPairs--;
                        Salvo(aircraft);
                    }
                }
                else if (held && _sinceSalvoS >= _c.SalvoIntervalS - 1e-9)
                {
                    _sinceSalvoS -= _c.SalvoIntervalS;
                    Salvo(aircraft);
                }
            }
            _wasHeld = held;
        }

        public void Reset()
        {
            _flares.Clear();
            Left = _c.Flares;
            _nextId = 0;
            _wasHeld = false;
            _sinceSalvoS = 0.0;
            _pendingPairs = 0;
        }

        private void Salvo(in AircraftState a)
        {
            Vec3 vel = a.Attitude.RotateBodyToEarth(a.VelocityBody);
            for (int k = 0; k < _c.FlaresPerSalvo && Left > 0; k++)
            {
                double side = k % 2 == 0 ? _c.FlareEjectSideMps : -_c.FlareEjectSideMps;
                double intensity = Clamp(1.0 + _c.FlareIntensitySd * _rng.NextGaussian(), 0.5, 1.5);
                double burn = Clamp(1.0 + _c.FlareBurnSd * _rng.NextGaussian(), 0.7, 1.3);
                double push = Clamp(1.0 + _c.FlareEjectSd * _rng.NextGaussian(), 0.0, 2.0);
                Vec3 body = new Vec3(0.0, side, _c.FlareEjectDownMps) * push;
                double len = body.Length;
                body = body + new Vec3(_rng.NextGaussian(), _rng.NextGaussian(), _rng.NextGaussian())
                              * (len * _c.FlareEjectDirSdRad);
                Vec3 eject = a.Attitude.RotateBodyToEarth(body);
                _flares.Add(new Flare
                {
                    PositionNed = a.PositionNed, VelocityNed = vel + eject, AgeS = 0.0, Id = ++_nextId,
                    IntensityScale = intensity, BurnScale = burn
                });
                Left--;
            }
        }

        private static double Clamp(double x, double lo, double hi)
        {
            return x < lo ? lo : (x > hi ? hi : x);
        }
    }
}
