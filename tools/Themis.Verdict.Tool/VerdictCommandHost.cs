using System.Reflection;
using System.Text.Json;
using Microsoft.ML.OnnxRuntime;

namespace Themis.Verdict.Tool;

/// <summary>Dispatches built-in command groups and centralizes help and failure handling.</summary>
internal sealed class VerdictCommandHost
{
    private readonly Dictionary<string, Dictionary<string, IVerdictCommand>> _groups =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly TextWriter _output;
    private readonly TextWriter _error;

    /// <summary>Creates a host from the commands included in this tool.</summary>
    /// <param name="commands">Commands registered by the executable.</param>
    /// <param name="output">Optional standard output writer; defaults to <see cref="Console.Out"/>.</param>
    /// <param name="error">Optional standard error writer; defaults to <see cref="Console.Error"/>.</param>
    internal VerdictCommandHost(
        IEnumerable<IVerdictCommand> commands,
        TextWriter? output = null,
        TextWriter? error = null)
    {
        ArgumentNullException.ThrowIfNull(commands);
        _output = output ?? Console.Out;
        _error = error ?? Console.Error;
        foreach (var command in commands)
        {
            ArgumentNullException.ThrowIfNull(command);
            if (!_groups.TryGetValue(command.Group, out var group))
                _groups.Add(command.Group, group = new(StringComparer.OrdinalIgnoreCase));
            if (!group.TryAdd(command.Name, command))
                throw new ArgumentException(
                    $"Command '{command.Group} {command.Name}' is registered more than once.",
                    nameof(commands));
        }
    }

    /// <summary>Runs a command or displays the most relevant help page.</summary>
    /// <param name="args">Arguments passed to the executable.</param>
    /// <param name="cancellationToken">Token used to cancel command work.</param>
    /// <returns>The process exit code.</returns>
    internal async Task<int> RunAsync(string[] args, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (args.Length == 0 || IsHelp(args[0]))
        {
            PrintRootUsage();
            return 0;
        }

        if (args.Length == 1 && IsVersion(args[0]))
        {
            _output.WriteLine($"Themis Verdict {GetToolVersion()}");
            return 0;
        }

        if (!_groups.TryGetValue(args[0], out var group))
        {
            _error.WriteLine($"Unknown command group '{args[0]}'.");
            PrintRootUsage();
            return 2;
        }

        if (args.Length == 1 || IsHelp(args[1]))
        {
            PrintGroupUsage(args[0], group);
            return args.Length == 1 ? 2 : 0;
        }

        if (!group.TryGetValue(args[1], out var command))
        {
            _error.WriteLine($"Unknown command '{args[0]} {args[1]}'.");
            PrintGroupUsage(args[0], group);
            return 2;
        }

        if (args.Length == 3 && IsHelp(args[2]))
        {
            PrintCommandUsage(command);
            return 0;
        }

        try
        {
            return await command.ExecuteAsync(args[2..], cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            _error.WriteLine("Operation cancelled.");
            return 130;
        }
        catch (Exception exception) when (exception is
            ArgumentException or
            FormatException or
            InvalidDataException or
            InvalidOperationException or
            IOException or
            UnauthorizedAccessException or
            HttpRequestException or
            JsonException or
            NotSupportedException or
            OnnxRuntimeException)
        {
            _error.WriteLine($"Error: {exception.Message}");
            return 1;
        }
    }

    private void PrintRootUsage()
    {
        _output.WriteLine("""
            Themis Verdict

            Usage:
              themis-verdict <group> <command> [options]
              themis-verdict --version
              themis-verdict --help

            Groups:
            """);
        foreach (var (groupName, commands) in _groups.OrderBy(static pair => pair.Key, StringComparer.Ordinal))
        {
            _output.WriteLine($"  {groupName}");
            foreach (var command in commands.Values.OrderBy(static item => item.Name, StringComparer.Ordinal))
                _output.WriteLine($"    {command.Name,-12} {command.Description}");
        }
    }

    private void PrintGroupUsage(string groupName, IReadOnlyDictionary<string, IVerdictCommand> commands)
    {
        _output.WriteLine($"Themis Verdict {groupName} commands:");
        foreach (var command in commands.Values.OrderBy(static item => item.Name, StringComparer.Ordinal))
            _output.WriteLine($"  {command.Name,-12} {command.Description}");
        _output.WriteLine($"Use 'themis-verdict {groupName} <command> --help' for command options.");
    }

    private void PrintCommandUsage(IVerdictCommand command) =>
        _output.WriteLine($"""
            {command.Description}

            Usage:
              themis-verdict {command.Group} {command.Usage}
            """);

    private static bool IsHelp(string value) =>
        value is "--help" or "-h" or "help";

    private static bool IsVersion(string value) =>
        value is "--version" or "-v";

    /// <summary>Gets the tool version from assembly metadata without build metadata suffixes.</summary>
    /// <returns>The semantic version string.</returns>
    internal static string GetToolVersion()
    {
        var assembly = typeof(VerdictCommandHost).Assembly;
        var informational = assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(informational))
        {
            var plusIndex = informational.IndexOf('+', StringComparison.Ordinal);
            return plusIndex >= 0 ? informational[..plusIndex] : informational;
        }

        return assembly.GetName().Version?.ToString() ?? "0.0.0";
    }
}
