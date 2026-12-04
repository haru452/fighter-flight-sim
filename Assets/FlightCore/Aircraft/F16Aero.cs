using FlightCore.Atmosphere;
using FlightCore.Dynamics;
using FlightCore.Math;

namespace FlightCore.Aircraft
{
    /// <summary>The six non-dimensional coefficients (after damping and cg correction).</summary>
    public struct AeroCoefficients
    {
        public double CX, CY, CZ, Cl, Cm, Cn;
    }

    /// <summary>
    /// F-16 aerodynamic force and moment (body FRD axes, SI). Thrust and gravity are NOT included.
    /// Source of the formulas: Stevens and Lewis, Aircraft Control and Simulation, Appendix A / Chapter 3
    /// (F-16 subroutines CX, CY, CZ, CL, CM, CN, DAMP, DLDA..DNDR). Page numbers to be confirmed against
    /// the book (we do not have it; see docs/notes/stevens-lewis-f16-model.md).
    /// Force = qS (CX, CY, CZ); Moment = (qSb Cl, qSc Cm, qSb Cn). Table angles are in degrees.
    /// Out-of-table lookups are clamped by the tables; any clamp, or |beta| above 30 deg, sets AeroOutOfRange.
    /// Surface commands are limited to the actuator range (ControlInputs.Clamped) before use; this is a physical
    /// limit, not a hidden correction, and FlightFlags.ControlClamped is set when it changed anything.
    /// </summary>
    public class F16Aero : IForceModel
    {
        /// <summary>Below this airspeed [m/s] the damping terms (which divide by VT) are skipped.</summary>
        public const double MinSpeedForDampingMs = 1e-3;
        private const double BetaLimitDeg = 30.0;
        private const double RadToDeg = 180.0 / System.Math.PI;

        private readonly F16Data _d;
        private readonly MassProperties _m;

        public F16Aero(F16Data data, MassProperties mass)
        {
            _d = data;
            _m = mass;
        }

        public ForceMoment Compute(in AircraftState s, in ControlInputs u, in AirData air, ref FlightFlags flags)
        {
            Vec3 v = s.VelocityBody;
            double vt = v.Length;
            double alpha = System.Math.Atan2(v.Z, v.X);
            double beta = vt > 0.0 ? System.Math.Asin(Clamp(v.Y / vt, -1.0, 1.0)) : 0.0;

            bool oor;
            ControlInputs uc = u.Clamped();
            if (uc.Throttle != u.Throttle || uc.ElevatorRad != u.ElevatorRad ||
                uc.AileronRad != u.AileronRad || uc.RudderRad != u.RudderRad) flags.ControlClamped = true;
            AeroCoefficients c = Coefficients(alpha, beta, vt, s.OmegaBody, uc, _m.XcgFraction, out oor);
            if (oor) flags.AeroOutOfRange = true;

            double qS = 0.5 * air.Density * vt * vt * _m.WingAreaM2;
            ForceMoment fm;
            fm.Force = new Vec3(qS * c.CX, qS * c.CY, qS * c.CZ);
            fm.Moment = new Vec3(qS * _m.SpanM * c.Cl, qS * _m.ChordM * c.Cm, qS * _m.SpanM * c.Cn);
            return fm;
        }

        /// <summary>Coefficient build-up. Angles in rad, speed in m/s, omega = (p, q, r) rad/s.</summary>
        public AeroCoefficients Coefficients(double alphaRad, double betaRad, double vtMs, Vec3 omega,
                                             ControlInputs u, double xcg, out bool outOfRange)
        {
            double a = alphaRad * RadToDeg;
            double b = betaRad * RadToDeg;
            double elDeg = u.ElevatorRad * RadToDeg;
            double da = u.AileronRad * RadToDeg / 20.0;   // normalised aileron
            double dr = u.RudderRad * RadToDeg / 30.0;    // normalised rudder
            double sgn = b > 0.0 ? 1.0 : (b < 0.0 ? -1.0 : 0.0);
            double ab = System.Math.Abs(b);

            bool cl;
            bool any = ab > BetaLimitDeg;
            double cx = _d.Cx.Eval(a, elDeg, out cl); any |= cl;
            double cm = _d.Cm.Eval(a, elDeg, out cl); any |= cl;
            double czTab = _d.Cz.Eval(a, out cl); any |= cl;
            double clTab = sgn * _d.Cl.Eval(a, ab, out cl); any |= cl;
            double cnTab = sgn * _d.Cn.Eval(a, ab, out cl); any |= cl;
            double dlda = _d.Dlda.Eval(a, b, out cl); any |= cl;
            double dldr = _d.Dldr.Eval(a, b, out cl); any |= cl;
            double dnda = _d.Dnda.Eval(a, b, out cl); any |= cl;
            double dndr = _d.Dndr.Eval(a, b, out cl); any |= cl;

            double bb = b / 57.3;
            double cy = -0.02 * b + 0.021 * da + 0.086 * dr;
            double cz = czTab * (1.0 - bb * bb) - 0.19 * (elDeg / 25.0);
            double cL = clTab + dlda * da + dldr * dr;
            double cN = cnTab + dnda * da + dndr * dr;
            double cM = cm;
            double cX = cx;

            if (vtMs > MinSpeedForDampingMs)
            {
                double cxq = _d.Damp[0].Eval(a, out cl); any |= cl;
                double cyr = _d.Damp[1].Eval(a, out cl); any |= cl;
                double cyp = _d.Damp[2].Eval(a, out cl); any |= cl;
                double czq = _d.Damp[3].Eval(a, out cl); any |= cl;
                double clr = _d.Damp[4].Eval(a, out cl); any |= cl;
                double clp = _d.Damp[5].Eval(a, out cl); any |= cl;
                double cmq = _d.Damp[6].Eval(a, out cl); any |= cl;
                double cnr = _d.Damp[7].Eval(a, out cl); any |= cl;
                double cnp = _d.Damp[8].Eval(a, out cl); any |= cl;
                double pitch = _m.ChordM * omega.Y / (2.0 * vtMs);
                double roll = _m.SpanM * omega.X / (2.0 * vtMs);
                double yaw = _m.SpanM * omega.Z / (2.0 * vtMs);
                cX += cxq * pitch;                    // CXq
                cy += cyr * yaw + cyp * roll;       // CYr, CYp
                cz += czq * pitch;                    // CZq
                cL += clr * yaw + clp * roll;       // Clr, Clp
                cM += cmq * pitch;                    // Cmq
                cN += cnr * yaw + cnp * roll;       // Cnr, Cnp
            }

            double dx = _m.XcgRefFraction - xcg;
            cM += cz * dx;
            cN -= cy * dx * _m.ChordM / _m.SpanM;

            outOfRange = any;
            AeroCoefficients r;
            r.CX = cX; r.CY = cy; r.CZ = cz; r.Cl = cL; r.Cm = cM; r.Cn = cN;
            return r;
        }

        private static double Clamp(double v, double lo, double hi)
        {
            return v < lo ? lo : (v > hi ? hi : v);
        }
    }
}
