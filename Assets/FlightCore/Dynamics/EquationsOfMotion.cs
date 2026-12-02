using FlightCore.Aircraft;
using FlightCore.Atmosphere;
using FlightCore.Math;

namespace FlightCore.Dynamics
{
    /// <summary>Time derivative of AircraftState (same units, per second).</summary>
    public struct StateDerivative
    {
        public Vec3 PositionNedDot;   // m/s, NED
        public Quat AttitudeDot;      // 1/2 q (x) (0, omega)
        public Vec3 VelocityBodyDot;  // m/s^2, body axes (rate of the body components)
        public Vec3 OmegaBodyDot;     // rad/s^2
        public double PowerLevelDot;  // 1/s
    }

    /// <summary>
    /// Rigid-body 6-DOF equations of motion, flat non-rotating earth (Stevens and Lewis, Chapter 3).
    /// Force:  vdot = F/m + R^T (0, 0, g) - omega x v                       (body FRD axes)
    /// Moment: I omegadot = M - omega x (I omega + h),  h = (hEngine, 0, 0)  (Ixz coupling, engine gyro)
    ///         with I = [[Ixx, 0, -Ixz], [0, Iyy, 0], [-Ixz, 0, Izz]]; this equals the book's c1..c9 form
    ///         with the constants computed exactly from the inertias (the book prints them rounded).
    /// Kinematics: position rate = R v (NED), attitude rate = Quat.Derivative(q, omega).
    /// Power level: F16Engine.PowerLevelRate when an F16Engine is among the models, otherwise 0.
    /// Altitude for the atmosphere = -PositionNed.Z. The attitude quaternion is used as given (unit length
    /// is the integrator's job). No division by airspeed happens here, so zero airspeed stays finite.
    /// </summary>
    public class EquationsOfMotion
    {
        public const double StandardGravity = 9.80665; // m/s^2

        private readonly MassProperties _m;
        private readonly IAtmosphere _atm;
        private readonly IForceModel[] _models;
        private readonly bool _hasEngine;

        public double Gravity { get; }
        public MassProperties Mass => _m;
        public IAtmosphere Atmosphere => _atm;
        /// <summary>The force models in evaluation order (do not modify).</summary>
        public IForceModel[] Models => _models;

        public EquationsOfMotion(MassProperties m, IAtmosphere atm, params IForceModel[] models)
            : this(m, atm, StandardGravity, models)
        {
        }

        public EquationsOfMotion(MassProperties m, IAtmosphere atm, double gravity, params IForceModel[] models)
        {
            _m = m;
            _atm = atm;
            Gravity = gravity;
            _models = models ?? new IForceModel[0];
            foreach (IForceModel model in _models)
                if (model is F16Engine) _hasEngine = true;
        }

        public StateDerivative Evaluate(in AircraftState s, in ControlInputs u, out FlightFlags flags)
        {
            flags = new FlightFlags();
            AirData air = _atm.At(-s.PositionNed.Z);
            if (air.OutOfRange) flags.AtmosphereOutOfRange = true;

            Vec3 force = new Vec3(0.0, 0.0, 0.0);
            Vec3 moment = new Vec3(0.0, 0.0, 0.0);
            foreach (IForceModel model in _models)
            {
                ForceMoment fm = model.Compute(s, u, air, ref flags);
                force += fm.Force;
                moment += fm.Moment;
            }

            Quat q = s.Attitude;
            Vec3 v = s.VelocityBody;
            Vec3 w = s.OmegaBody;

            StateDerivative d;
            Vec3 gBody = q.RotateEarthToBody(new Vec3(0.0, 0.0, Gravity));
            d.VelocityBodyDot = force / _m.MassKg + gBody - Vec3.Cross(w, v);
            d.OmegaBodyDot = AngularAcceleration(w, moment);
            d.PositionNedDot = q.RotateBodyToEarth(v);
            d.AttitudeDot = Quat.Derivative(q, w);

            if (_hasEngine)
            {
                if (!(u.Throttle >= 0.0 && u.Throttle <= 1.0)) flags.ControlClamped = true;
                d.PowerLevelDot = F16Engine.PowerLevelRate(s.PowerLevel, u.Throttle);
            }
            else
            {
                d.PowerLevelDot = 0.0;
            }
            return d;
        }

        /// <summary>Solves I wdot = M - w x (I w + h) for wdot (xz-plane symmetric inertia).</summary>
        private Vec3 AngularAcceleration(Vec3 w, Vec3 moment)
        {
            double ixx = _m.Ixx, iyy = _m.Iyy, izz = _m.Izz, ixz = _m.Ixz;
            var h = new Vec3(ixx * w.X - ixz * w.Z + _m.EngineAngularMomentum,
                             iyy * w.Y,
                             -ixz * w.X + izz * w.Z);
            Vec3 rhs = moment - Vec3.Cross(w, h);
            double gamma = ixx * izz - ixz * ixz;
            return new Vec3((izz * rhs.X + ixz * rhs.Z) / gamma,
                            rhs.Y / iyy,
                            (ixz * rhs.X + ixx * rhs.Z) / gamma);
        }
    }
}
