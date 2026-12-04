using Xunit;

namespace FlightCore.UnitTests
{
    public class SmokeTests
    {
        [Fact]
        public void Core_assembly_loads()
        {
            Assert.Equal("FlightCore", typeof(FlightCore.CoreInfo).Namespace);
        }
    }
}
