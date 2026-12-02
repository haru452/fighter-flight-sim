using System;
using System.IO;
using FlightCore.Aircraft;
using FlightCore.Atmosphere;
using FlightCore.Dynamics;
using FlightCore.Math;
using Xunit;

namespace FlightCore.UnitTests
{
    public class F16AeroTests
    {
        private static string FindDataDir()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                string cand = Path.Combine(dir.FullName, "Assets", "StreamingAssets", "FlightData", "f16");
                if (Directory.Exists(cand)) return cand;
                dir = dir.Parent;
            }
            throw new DirectoryNotFoundException("f16 data dir not found");
        }

        private static F16Aero Make(double xcg)
        {
            string d = FindDataDir();
            var data = F16Data.Load(name => File.ReadAllText(Path.Combine(d, name)));
            return new F16Aero(data, MassProperties.F16(xcg));
        }

        private static AircraftState StateAt(double vt, double alpha, double beta, Vec3 omega)
        {
            var s = new AircraftState();
            s.VelocityBody = new Vec3(vt * System.Math.Cos(alpha) * System.Math.Cos(beta), vt * System.Math.Sin(beta), vt * System.Math.Sin(alpha) * System.Math.Cos(beta));
            s.OmegaBody = omega;
            s.Attitude = Quat.Identity;
            return s;
        }

        private static AirData Air(double rho)
        {
            return new AirData { Density = rho, Temperature = 288.15, Pressure = 101325.0, SpeedOfSound = 340.3 };
        }

        [Fact]
        public void MassProperties_F16_converts_to_SI()
        {
            var m = MassProperties.F16(0.35);
            Assert.Equal(637.16, m.MassKg / Units.SlugToKg, 9);
            Assert.True(System.Math.Abs(m.MassKg * 9.80665 / Units.LbfToN - 20500.0) < 5.0); // g differs by 0.01%
            Assert.Equal(9496.0, m.Ixx / Units.SlugFt2ToKgM2, 9);
            Assert.Equal(55814.0, m.Iyy / Units.SlugFt2ToKgM2, 9);
            Assert.Equal(63100.0, m.Izz / Units.SlugFt2ToKgM2, 9);
            Assert.Equal(982.0, m.Ixz / Units.SlugFt2ToKgM2, 9);
            Assert.Equal(160.0, m.EngineAngularMomentum / Units.SlugFt2ToKgM2, 9);
            Assert.Equal(300.0, m.WingAreaM2 / (Units.FtToM * Units.FtToM), 9);
            Assert.Equal(30.0, m.SpanM / Units.FtToM, 9);
            Assert.Equal(11.32, m.ChordM / Units.FtToM, 9);
            Assert.Equal(0.35, m.XcgRefFraction, 12);
            Assert.Equal(0.35, m.XcgFraction, 12);
        }

        [Fact]
        public void ControlInputs_clamp_to_book_limits()
        {
            var u = new ControlInputs { Throttle = 1.5, ElevatorRad = 1.0, AileronRad = -1.0, RudderRad = 1.0 }.Clamped();
            Assert.Equal(1.0, u.Throttle);
            Assert.Equal(25.0, u.ElevatorRad / Units.DegToRad, 9);
            Assert.Equal(-21.5, u.AileronRad / Units.DegToRad, 9);
            Assert.Equal(30.0, u.RudderRad / Units.DegToRad, 9);
            Assert.Equal(0.0, new ControlInputs { Throttle = -1.0 }.Clamped().Throttle);
        }

        // Expected values come from an independent Python implementation of the book build-up:
        // scratchpad/task5/crosscheck.py (reads the CSVs, own bilinear interpolation).
        // (Cl re-computed after cl.csv rows alpha 15..25 were corrected to the textbook values in Task 6;
        //  base cl(alpha,|beta|) is now 0.024116269, Cl 0.057958217.)
        // State: VT=500 ft/s, alpha=0.5 rad (28.6479 deg), beta=-0.2 rad (-11.4592 deg),
        // P=0.7, Q=-0.8, R=0.9, el=20, ail=-15, rud=-20 deg, xcg=0.4.
        // Intermediates: CZ(alpha)=-1.843716, cx(a,el)=0.057403, cm(a,el)=-0.112035,
        // damp CXq=1.648732 CYr=0.561065 CYp=0.543665 CZq=-28.783662 Clr=0.614287 Clp=-0.247307
        //      Cmq=-6.145916 Cnr=-0.591485 Cnp=0.135408; Cm,Cn before xcg: -0.0563773, -0.0045883.
        [Fact]
        public void Coefficients_match_book_example()
        {
            var aero = Make(0.4);
            var u = new ControlInputs
            {
                ElevatorRad = 20.0 * Units.DegToRad,
                AileronRad = -15.0 * Units.DegToRad,
                RudderRad = -20.0 * Units.DegToRad,
            };
            bool oor;
            var c = aero.Coefficients(0.5, -0.2, 500.0 * Units.FtToM, new Vec3(0.7, -0.8, 0.9), u, 0.4, out oor);
            Assert.False(oor);
            Assert.Equal(0.042471907032115994, c.CX, 6);
            Assert.Equal(0.18266549852771624, c.CY, 6);
            Assert.Equal(-1.6613130171232102, c.CZ, 6);
            Assert.Equal(0.057958217058517426, c.Cl, 6);
            Assert.Equal(0.026688345307853828, c.Cm, 6);
            Assert.Equal(-0.0011420203097827837, c.Cn, 6);
        }

        [Fact]
        public void Force_and_moment_scale_with_dynamic_pressure_and_geometry()
        {
            var aero = Make(0.4);
            var u = new ControlInputs { ElevatorRad = 20.0 * Units.DegToRad, AileronRad = -15.0 * Units.DegToRad, RudderRad = -20.0 * Units.DegToRad };
            double vt = 500.0 * Units.FtToM;
            var s = StateAt(vt, 0.5, -0.2, new Vec3(0.7, -0.8, 0.9));
            var flags = new FlightFlags();
            var fm = aero.Compute(s, u, Air(1.0), ref flags);
            Assert.False(flags.AeroOutOfRange);
            var m = MassProperties.F16(0.4);
            double qS = 0.5 * vt * vt * m.WingAreaM2;
            Assert.Equal(qS * 0.042471907032115994, fm.Force.X, 3);
            Assert.Equal(qS * -1.6613130171232102, fm.Force.Z, 3);
            Assert.Equal(qS * m.ChordM * 0.026688345307853828, fm.Moment.Y, 3);
            Assert.Equal(qS * m.SpanM * 0.057958217058517426, fm.Moment.X, 3);
        }

        [Fact]
        public void Alpha_beyond_45deg_clamps_and_flags()
        {
            var aero = Make(0.35);
            var s = StateAt(100.0, 60.0 * Units.DegToRad, 0.0, new Vec3(0, 0.1, 0));
            var flags = new FlightFlags();
            var fm = aero.Compute(s, new ControlInputs(), Air(1.225), ref flags);
            Assert.True(flags.AeroOutOfRange);
            Assert.False(double.IsNaN(fm.Force.X) || double.IsNaN(fm.Force.Y) || double.IsNaN(fm.Force.Z));
            Assert.False(double.IsNaN(fm.Moment.X) || double.IsNaN(fm.Moment.Y) || double.IsNaN(fm.Moment.Z));
        }

        [Fact]
        public void Inverted_flight_beta_beyond_30deg_flags()
        {
            var aero = Make(0.35);
            var s = StateAt(100.0, 0.1, 40.0 * Units.DegToRad, Vec3Zero());
            var flags = new FlightFlags();
            var fm = aero.Compute(s, new ControlInputs(), Air(1.225), ref flags);
            Assert.True(flags.AeroOutOfRange);
            foreach (double x in new[] { fm.Force.X, fm.Force.Y, fm.Force.Z, fm.Moment.X, fm.Moment.Y, fm.Moment.Z })
                Assert.False(double.IsNaN(x) || double.IsInfinity(x));
        }

        [Fact]
        public void Over_limit_elevator_is_clamped_and_flagged()
        {
            var aero = Make(0.35);
            var s = StateAt(150.0, 0.1, 0.0, Vec3Zero());
            var f1 = new FlightFlags();
            var over = aero.Compute(s, new ControlInputs { ElevatorRad = 40.0 * Units.DegToRad }, Air(1.225), ref f1);
            var f2 = new FlightFlags();
            var lim = aero.Compute(s, new ControlInputs { ElevatorRad = 25.0 * Units.DegToRad }, Air(1.225), ref f2);
            Assert.True(f1.ControlClamped);
            Assert.False(f2.ControlClamped);
            Assert.Equal(lim.Force.Z, over.Force.Z, 9);
            Assert.Equal(lim.Moment.Y, over.Moment.Y, 9);
        }

        [Fact]
        public void In_range_state_does_not_flag()
        {
            var aero = Make(0.35);
            var s = StateAt(150.0, 0.05, 0.02, Vec3Zero());
            var flags = new FlightFlags();
            aero.Compute(s, new ControlInputs(), Air(1.225), ref flags);
            Assert.False(flags.AeroOutOfRange);
        }

        [Fact]
        public void Zero_airspeed_gives_zero_finite_output()
        {
            var aero = Make(0.35);
            var s = StateAt(0.0, 0.0, 0.0, new Vec3(1, 1, 1));
            var flags = new FlightFlags();
            var fm = aero.Compute(s, new ControlInputs(), Air(1.225), ref flags);
            Assert.Equal(0.0, fm.Force.Length);
            Assert.Equal(0.0, fm.Moment.Length);
            Assert.False(double.IsNaN(fm.Force.X));
        }

        private static Vec3 Vec3Zero() { return new Vec3(0, 0, 0); }
    }
}
