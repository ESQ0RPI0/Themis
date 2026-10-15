namespace Themis.Tests.Fixtures;

public static class EmailCleaner
{
    public static EmailState Clean(string email)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(email);
        var lines = email.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        static string? Header(string[] source, string prefix) =>
            source.FirstOrDefault(x => x.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))?[prefix.Length..].Trim();

        var body = lines.SkipWhile(x => !string.IsNullOrWhiteSpace(x)).Skip(1).ToList();
        var quote = body.FindIndex(x =>
            x.StartsWith('>') || (x.StartsWith("On ", StringComparison.OrdinalIgnoreCase) &&
                                  x.Contains("wrote:", StringComparison.OrdinalIgnoreCase)));
        var removed = quote >= 0;
        if (removed)
            body = body[..quote];
        return new(
            string.Join(Environment.NewLine, body).Trim(),
            Header(lines, "Subject:"),
            Header(lines, "From:"),
            Header(lines, "To:")?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [],
            removed);
    }
}
