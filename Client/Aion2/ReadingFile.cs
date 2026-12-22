using System.IO;
using System.Text.Json;

namespace AionDPS.Aion2;

/// <summary>The name -> reading dictionary that Aion2Kinah, Aion2Stones and Aion2CubeKeys keep between two starts.</summary>
internal static class ReadingFile
{
    public static Dictionary<string, T> Read<T>(string path)
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<Dictionary<string, T>>(File.ReadAllText(path)) ?? new() : new();
        }
        catch (Exception)
        {
            return new();
        }
    }

    public static void Write<T>(string path, Dictionary<string, T>? all)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(all));
        }
        catch (Exception)
        {
            // a read-only profile folder: the numbers stay in memory
        }
    }
}
