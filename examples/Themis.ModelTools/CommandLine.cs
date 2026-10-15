/// <summary>Parses and validates name/value command-line options.</summary>
internal sealed class CommandLine
{
    private readonly Dictionary<string, List<string>> _values = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Parses alternating option names and values.</summary>
    /// <param name="args">Option arguments without the command name.</param>
    /// <returns>The parsed option collection.</returns>
    internal static CommandLine Parse(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        var command = new CommandLine();
        for (var index = 0; index < args.Length; index++)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(args[index]);
            if (!args[index].StartsWith("--", StringComparison.Ordinal) || index + 1 >= args.Length)
                throw new ArgumentException($"Expected an option followed by a value near '{args[index]}'.");
            var key = args[index][2..];
            ArgumentException.ThrowIfNullOrWhiteSpace(key);
            ArgumentException.ThrowIfNullOrWhiteSpace(args[index + 1]);
            command._values.TryAdd(key, []);
            command._values[key].Add(args[++index]);
        }
        return command;
    }

    /// <summary>Gets a required option value.</summary>
    /// <param name="name">Option name without the leading dashes.</param>
    /// <returns>The supplied option value.</returns>
    internal string Required(string name) =>
        Get(name) ?? throw new ArgumentException($"Missing required option '--{name}'.");

    /// <summary>Gets an optional option value.</summary>
    /// <param name="name">Option name without the leading dashes.</param>
    /// <returns>The last supplied value, or <see langword="null"/> when absent.</returns>
    internal string? Get(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return _values.TryGetValue(name, out var values) && values.Count > 0 ? values[^1] : null;
    }

    /// <summary>Gets an optional option value or its default.</summary>
    /// <param name="name">Option name without the leading dashes.</param>
    /// <param name="fallback">Value returned when the option is absent.</param>
    /// <returns>The last supplied value, or <paramref name="fallback"/> when absent.</returns>
    internal string Get(string name, string fallback)
    {
        ArgumentNullException.ThrowIfNull(fallback);
        return Get(name) ?? fallback;
    }

    /// <summary>Gets an optional integer option value.</summary>
    /// <param name="name">Option name without the leading dashes.</param>
    /// <param name="fallback">Value returned when the option is absent.</param>
    /// <returns>The parsed value, or <paramref name="fallback"/> when absent.</returns>
    internal int GetInt(string name, int fallback)
    {
        var rawValue = Get(name);
        if (rawValue is null)
            return fallback;
        return int.TryParse(rawValue, out var value)
            ? value
            : throw new ArgumentException($"Option '--{name}' must be an integer.");
    }

    /// <summary>Gets an optional Boolean option value.</summary>
    /// <param name="name">Option name without the leading dashes.</param>
    /// <param name="fallback">Value returned when the option is absent.</param>
    /// <returns>The parsed value, or <paramref name="fallback"/> when absent.</returns>
    internal bool GetBool(string name, bool fallback)
    {
        var value = Get(name);
        if (value is null)
            return fallback;
        return bool.TryParse(value, out var parsed)
            ? parsed
            : throw new ArgumentException($"Option '--{name}' must be 'true' or 'false'.");
    }

    /// <summary>Gets every value supplied for a repeatable option.</summary>
    /// <param name="name">Option name without the leading dashes.</param>
    /// <returns>All supplied values in their original order.</returns>
    internal IEnumerable<string> GetMany(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return _values.TryGetValue(name, out var values) ? values : [];
    }

    /// <summary>Rejects options not listed for the selected command.</summary>
    /// <param name="names">Allowed option names without leading dashes.</param>
    internal void ValidateAllowedOptions(params string[] names)
    {
        ArgumentNullException.ThrowIfNull(names);
        foreach (var name in names)
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var allowed = names.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var unknown = _values.Keys.FirstOrDefault(key => !allowed.Contains(key));
        if (unknown is not null)
            throw new ArgumentException($"Unknown option '--{unknown}'.");
    }
}
