using System.Text.Json.Nodes;

namespace TierFence.Tests.Support;

internal static class JsonPaths
{
    /// <summary>Every path present in a JSON document, in the same notation the catalog uses.</summary>
    public static IReadOnlyList<string> Of(string json)
    {
        var paths = new SortedSet<string>(StringComparer.Ordinal);
        Collect(JsonNode.Parse(json), "$", paths);
        return [.. paths];
    }

    private static void Collect(JsonNode? node, string path, SortedSet<string> paths)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var (name, child) in obj)
                {
                    var childPath = $"{path}.{name}";
                    paths.Add(childPath);
                    Collect(child, childPath, paths);
                }

                break;
            case JsonArray array:
                foreach (var item in array)
                    Collect(item, path + "[*]", paths);
                break;
        }
    }
}
