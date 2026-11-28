namespace TierFence.Tests.Support;

/// <summary>
/// Minimal approved-file snapshots. On a mismatch the actual text is written next to the approved
/// file as *.received.json; review it and copy it over the approved file if the change is intended.
/// </summary>
internal static class Snapshot
{
    public static string ReadApproved(string name) =>
        File.ReadAllText(PathFor(name, "approved")).ReplaceLineEndings("\n");

    public static void Match(string actual, string name)
    {
        var approvedPath = PathFor(name, "approved");
        var receivedPath = PathFor(name, "received");
        var approved = File.Exists(approvedPath) ? ReadApproved(name) : null;

        if (approved == actual)
        {
            File.Delete(receivedPath);
            return;
        }

        File.WriteAllText(receivedPath, actual);
        Assert.Fail($"Snapshot '{name}' does not match. Compare {receivedPath} with {approvedPath} and, if the change is intended, replace the approved file.");
    }

    private static string PathFor(string name, string kind) =>
        Path.Combine(RepositoryRoot(), "tests", "TierFence.Tests", "Snapshots", $"{name}.{kind}.json");

    private static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "TierFence.slnx")))
                return dir.FullName;
        }

        throw new InvalidOperationException("Could not find the repository root (TierFence.slnx) above " + AppContext.BaseDirectory);
    }
}
