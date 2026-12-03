namespace FlightCore.Atmosphere
{
    /// <summary>Maps the atmosphere names used in scenario files to IAtmosphere instances.</summary>
    public static class AtmosphereFactory
    {
        public const string Isa1976Name = "isa1976";
        public const string StevensLewisName = "stevensLewis";

        public static bool IsKnown(string name)
        {
            return name == Isa1976Name || name == StevensLewisName;
        }

        /// <summary>"isa1976" -> Isa1976, "stevensLewis" -> StevensLewisAtmosphere; any other name throws.</summary>
        public static IAtmosphere FromName(string name)
        {
            if (name == Isa1976Name) return new Isa1976();
            if (name == StevensLewisName) return new StevensLewisAtmosphere();
            throw new System.ArgumentException("unknown atmosphere '" + name + "' (use " + Isa1976Name + " or "
                                               + StevensLewisName + ")", "name");
        }
    }
}
