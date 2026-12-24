using Microsoft.Extensions.DependencyInjection;
using Themis;
using Themis.Core;
using Themis.LocalOnnx;

namespace Themis.LocalOnnx;

/// <summary>Runs one typed decision against an existing local ONNX bundle.</summary>
public static class Program
{
    /// <summary>Runs the console sample.</summary>
    /// <param name="args">Command-line arguments containing an absolute bundle path.</param>
    /// <returns>Zero on success or two for invalid arguments.</returns>
    public static Task<int> Main(string[] args) =>
        RunAsync(args, Console.Out, Console.Error);

    /// <summary>Runs the sample through caller-provided output streams for repeatable CLI testing.</summary>
    /// <param name="args">Command-line arguments containing an absolute bundle path.</param>
    /// <param name="output">Destination for normal output.</param>
    /// <param name="error">Destination for validation output.</param>
    /// <param name="cancellationToken">Token used to cancel inference.</param>
    /// <returns>Zero on success or two for invalid arguments.</returns>
    public static async Task<int> RunAsync(
        IReadOnlyList<string> args,
        TextWriter output,
        TextWriter error,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);

        if (!CommandLineArguments.TryParse(args, out var commandLine, out var parseError))
        {
            await error.WriteLineAsync($"Error: {parseError}");
            await error.WriteLineAsync();
            await error.WriteLineAsync(CommandLineArguments.GetHelpText());
            return 2;
        }

        if (commandLine.ShowHelp)
        {
            await output.WriteLineAsync(CommandLineArguments.GetHelpText());
            return 0;
        }

        var services = new ServiceCollection();
        services.AddThemis(options =>
        {
            options.ModelBundleDirectory = commandLine.BundlePath;
            options.AllowModelDownloads = false;
            options.PackOnMissingManifest = false;
        });

        await using var serviceProvider = services.BuildServiceProvider();
        var router = serviceProvider.GetRequiredService<ThemisDecisionRouter>();
        var state = new LocalDecisionState(
            "A duplicate annual subscription charge appeared after renewal.",
            "One customer is affected and the second charge is visible as settled.",
            CallbackRequested: false);

        var decision = await router.PredictSchemaAsync<LocalOnnxDecisionSchema, LocalDecisionState>(
            new(state, Task: "support-response", Language: "en"),
            cancellationToken);

        await output.WriteLineAsync(decision.Result.Format());
        return 0;
    }
}
