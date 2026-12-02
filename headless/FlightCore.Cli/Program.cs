using System;

namespace FlightCore.Cli
{
    public static class Program
    {
        public static int Main(string[] args)
        {
            Console.WriteLine("FlightCore " + CoreInfo.Version);
            return 0;
        }
    }
}
