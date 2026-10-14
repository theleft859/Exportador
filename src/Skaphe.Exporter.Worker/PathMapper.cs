namespace Skaphe.Exporter.Worker;

public static class PathMapper
{
    public static string Translate(string path, IConfiguration cfg)
    {
        if (string.IsNullOrWhiteSpace(path)) return path;
        var mappings = cfg.GetSection("PathMappings").Get<List<PathMapping>>() ?? [];
        foreach (var m in mappings.OrderByDescending(x => x.From.Length))
        {
            if (!path.StartsWith(m.From, StringComparison.OrdinalIgnoreCase)) continue;
            var suffix = path[m.From.Length..].TrimStart('/', '\\');
            return Path.Combine(m.To, suffix.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar));
        }
        return path;
    }
}

public sealed class PathMapping
{
    public string From { get; set; } = "";
    public string To { get; set; } = "";
}
