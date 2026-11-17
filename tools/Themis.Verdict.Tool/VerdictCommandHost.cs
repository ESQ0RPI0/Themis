using System.Text.Json;
using Microsoft.ML.OnnxRuntime;

namespace Themis.Verdict.Tool;

/// <summary>Dispatches built-in command groups and centralizes help and failure handling.</summary>
internal sealed class VerdictCommandHost
{
    private readonly Dictionary<string, Dictionary<string, IVerdictCommand>> _groups =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Creates a host from the commands included in this tool.</summary>
    /// <param name="commands">Commands registered by the executable.</param>
    internal VerdictCommandHost(IEnumerable<IVerdictCommand> commands)
    {
        ArgumentNullException.ThrowIfNull(commands);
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

        if (!_groups.TryGetValue(args[0], out var group))
        {
            Console.Error.WriteLine($"Unknown command group '{args[0]}'.");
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
            Console.Error.WriteLine($"Unknown command '{args[0]} {args[1]}'.");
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
            Console.Error.WriteLine("Operation cancelled.");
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
            Console.Error.WriteLine($"Error: {exception.Message}");
            return 1;
        }
    }

    private void PrintRootUsage()
    {
        Console.WriteLine("""
            Themis Verdict

            Usage:
              themis-verdict <group> <command> [options]

            Groups:
            """);
        foreach (var (groupName, commands) in _groups.OrderBy(static pair => pair.Key, StringComparer.Ordinal))
        {
            Console.WriteLine($"  {groupName}");
            foreach (var command in commands.Values.OrderBy(static item => item.Name, StringComparer.Ordinal))
                Console.WriteLine($"    {command.Name,-12} {command.Description}");
        }
    }

    private static void PrintGroupUsage(string groupName, IReadOnlyDictionary<string, IVerdictCommand> commands)
    {
        Console.WriteLine($"Themis Verdict {groupName} commands:");
        foreach (var command in commands.Values.OrderBy(static item => item.Name, StringComparer.Ordinal))
            Console.WriteLine($"  {command.Name,-12} {command.Description}");
        Console.WriteLine($"Use 'themis-verdict {groupName} <command> --help' for command options.");
    }

    private static void PrintCommandUsage(IVerdictCommand command) =>
        Console.WriteLine($"""
            {command.Description}

            Usage:
              themis-verdict {command.Group} {command.Usage}
            """);

    private static bool IsHelp(string value) =>
        value is "--help" or "-h" or "help";
}
