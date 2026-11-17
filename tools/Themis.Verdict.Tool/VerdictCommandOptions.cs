namespace Themis.Verdict.Tool;

/// <summary>Parses strict name/value options shared by Verdict commands.</summary>
internal sealed class VerdictCommandOptions
{
    private readonly Dictionary<string, string> _values;

    private VerdictCommandOptions(Dictionary<string, string> values) => _values = values;

    /// <summary>Parses options and rejects unknown, repeated, or valueless entries.</summary>
    /// <param name="args">Command arguments after the command name.</param>
    /// <param name="allowedNames">Allowed option names without leading dashes.</param>
    /// <returns>The parsed option values.</returns>
    internal static VerdictCommandOptions Parse(string[] args, params string[] allowedNames)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(allowedNames);
        var allowed = allowedNames.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < args.Length; index++)
        {
            var argument = args[index];
            if (!argument.StartsWith("--", StringComparison.Ordinal) ||
                index + 1 >= args.Length ||
                args[index + 1].StartsWith("--", StringComparison.Ordinal))
            {
                throw new ArgumentException($"Expected an option followed by a value near '{argument}'.");
            }

            var name = argument[2..];
            var value = args[++index];
            if (name.Length == 0 || string.IsNullOrWhiteSpace(value))
                throw new ArgumentException($"Option '{argument}' requires a value.");
            if (!allowed.Contains(name))
                throw new ArgumentException($"Unknown option '{argument}'.");
            if (!values.TryAdd(name, value))
                throw new ArgumentException($"Option '{argument}' cannot be repeated.");
        }

        return new(values);
    }

    /// <summary>Gets a required non-empty option value.</summary>
    /// <param name="name">Option name without leading dashes.</param>
    /// <returns>The supplied option value.</returns>
    internal string Required(string name) =>
        _values.TryGetValue(name, out var value)
            ? value
            : throw new ArgumentException($"Missing required option '--{name}'.");

    /// <summary>Gets an optional option value.</summary>
    /// <param name="name">Option name without leading dashes.</param>
    /// <returns>The supplied value, or <see langword="null"/> when absent.</returns>
    internal string? Get(string name) =>
        _values.TryGetValue(name, out var value) ? value : null;
}
