namespace NativeMaps.Sample;

/// <summary>
/// Finds the map file the sample shows, with no setup screen yet: the file named by the NATIVEMAPS_TEST_PMTILES
/// environment variable (the same one the real-data tests use), or else the largest .pmtiles file in the
/// "Anvil Maps" folder of the user profile, where Anvil keeps its offline maps.
/// </summary>
internal static class SampleMapFile
{
    public const string Variable = "NATIVEMAPS_TEST_PMTILES";

    public static string NotFoundMessage =>
        $"No map file found.\nSet the {Variable} environment variable to a Protomaps .pmtiles file, " +
        "or put one in the \"Anvil Maps\" folder of your user profile, then restart the sample.";

    public static string? Find()
    {
        var fromVariable = Environment.GetEnvironmentVariable(Variable);
        if (!string.IsNullOrWhiteSpace(fromVariable) && File.Exists(fromVariable))
            return fromVariable;

        var anvilMaps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Anvil Maps");
        if (!Directory.Exists(anvilMaps))
            return null;
        return new DirectoryInfo(anvilMaps)
            .EnumerateFiles("*.pmtiles")
            .OrderByDescending(file => file.Length)
            .FirstOrDefault()?.FullName;
    }
}
