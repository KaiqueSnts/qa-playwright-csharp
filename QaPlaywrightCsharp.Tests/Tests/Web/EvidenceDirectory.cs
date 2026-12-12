namespace QaPlaywrightCsharp.Tests.Tests.Web;

internal static class EvidenceDirectory
{
    public static string Resolve(string variable, string category)
    {
        var repository = FindRepository();
        var ignoredRoot = Path.Combine(repository, "TestEvidence");
        var configured = Environment.GetEnvironmentVariable(variable);
        if (string.IsNullOrWhiteSpace(configured))
            configured = Path.Combine(ignoredRoot, category);
        if (!Path.IsPathFullyQualified(configured))
            throw new InvalidOperationException($"{variable} must be absolute.");

        var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(configured));
        var relative = Path.GetRelativePath(repository, path);
        var insideRepository = IsRelativeChild(relative) || relative == ".";
        if (insideRepository && !IsRelativeChild(Path.GetRelativePath(ignoredRoot, path)))
            throw new InvalidOperationException($"{variable} must be under TestEvidence or outside the repository.");

        // Reject existing links/junctions, including broken ones. Do not follow a path into tracked files.
        for (var directory = new DirectoryInfo(path); directory is not null; directory = directory.Parent)
        {
            if (directory.LinkTarget is not null ||
                (directory.Exists && directory.Attributes.HasFlag(FileAttributes.ReparsePoint)))
                throw new InvalidOperationException($"{variable} cannot traverse links.");
            if (File.Exists(directory.FullName))
                throw new InvalidOperationException($"{variable} must name a directory.");
            if ((insideRepository ? IsRelativeChild(Path.GetRelativePath(repository, directory.FullName)) : true)
                && Path.Exists(Path.Combine(directory.FullName, ".git")))
                throw new InvalidOperationException($"{variable} cannot be inside another Git checkout.");
        }

        return path;
    }

    private static bool IsRelativeChild(string relative) =>
        relative != "." && relative != ".." && !Path.IsPathRooted(relative)
        && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);

    private static string FindRepository()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory);
             directory is not null;
             directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "QaPlaywrightCsharp.slnx")))
                return directory.FullName;
        }

        throw new InvalidOperationException("Evidence root could not be resolved from the test assembly.");
    }
}
