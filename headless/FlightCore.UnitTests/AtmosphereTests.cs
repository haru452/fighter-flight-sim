using FlightCore;
using FlightCore.Atmosphere;
using Xunit;

namespace FlightCore.UnitTests
{
    public class AtmosphereTests
    {
        private readonly Isa1976 _isa = new Isa1976();

        [Fact]
        public void Isa_sea_level()
        {
            AirData d = _isa.At(0.0);
            Assert.Equal(1.225, d.Density, 4);
            Assert.Equal(288.15, d.Temperature, 6);
            Assert.Equal(340.294, d.SpeedOfSound, 3);
            Assert.False(d.OutOfRange);
        }

        [Fact]
        public void Isa_11km()
        {
            AirData d = _isa.At(11000.0);
            Assert.Equal(216.65, d.Temperature, 6);
            Assert.Equal(0.36392, d.Density, 4);
        }

        [Fact]
        public void Isa_20km()
        {
            AirData d = _isa.At(20000.0);
            Assert.InRange(d.Density, 0.088035 - 1e-5, 0.088035 + 1e-5);
            Assert.False(d.OutOfRange);
        }

        [Fact]
        public void Isa_above_20km_clamps_and_flags()
        {
            AirData d = _isa.At(25000.0);
            AirData r = _isa.At(20000.0);
            Assert.Equal(r.Density, d.Density);
            Assert.Equal(r.Temperature, d.Temperature);
            Assert.Equal(r.Pressure, d.Pressure);
            Assert.Equal(r.SpeedOfSound, d.SpeedOfSound);
            Assert.True(d.OutOfRange);
        }

        [Fact]
        public void Isa_below_ground_clamps_and_flags()
        {
            AirData d = _isa.At(-100.0);
            AirData r = _isa.At(0.0);
            Assert.Equal(r.Density, d.Density);
            Assert.Equal(r.Temperature, d.Temperature);
            Assert.Equal(r.Pressure, d.Pressure);
            Assert.True(d.OutOfRange);
        }

        [Theory]
        [InlineData(10000.0)]
        [InlineData(40000.0)]
        public void StevensLewis_matches_book_formula(double hFt)
        {
            double tfac = 1.0 - 0.703e-5 * hFt;
            double tR = hFt >= 35000.0 ? 390.0 : 519.0 * tfac;
            double rhoSlug = 2.377e-3 * System.Math.Pow(tfac, 4.14);
            double aFt = System.Math.Sqrt(1.4 * 1716.3 * tR);

            double slugFt3ToKgM3 = Units.SlugToKg / (Units.FtToM * Units.FtToM * Units.FtToM);
            AirData d = new StevensLewisAtmosphere().At(hFt * Units.FtToM);

            Assert.Equal(rhoSlug * slugFt3ToKgM3, d.Density, 9);
            Assert.Equal(tR * 5.0 / 9.0, d.Temperature, 9);
            Assert.Equal(aFt * Units.FtToM, d.SpeedOfSound, 9);
            Assert.False(d.OutOfRange);
        }

        [Theory]
        [InlineData(200000.0 * Units.FtToM)]
        [InlineData(double.PositiveInfinity)]
        public void StevensLewis_above_cap_clamps_and_flags(double altM)
        {
            var sl = new StevensLewisAtmosphere();
            AirData d = sl.At(altM);
            AirData r = sl.At(20000.0);
            Assert.True(d.OutOfRange);
            Assert.True(double.IsFinite(d.Density) && double.IsFinite(d.Temperature)
                && double.IsFinite(d.Pressure) && double.IsFinite(d.SpeedOfSound));
            Assert.Equal(r.Density, d.Density);
            Assert.Equal(r.Temperature, d.Temperature);
        }

        [Fact]
        public void StevensLewis_below_ground_clamps_and_flags()
        {
            var sl = new StevensLewisAtmosphere();
            AirData d = sl.At(-100.0);
            AirData r = sl.At(0.0);
            Assert.True(d.OutOfRange);
            Assert.Equal(r.Density, d.Density);
            Assert.Equal(r.Temperature, d.Temperature);
        }
    }
}
