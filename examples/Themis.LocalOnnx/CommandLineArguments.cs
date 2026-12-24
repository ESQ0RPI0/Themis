namespace Themis.LocalOnnx;

/// <summary>Parses the local bundle path accepted by the sample.</summary>
/// <param name="BundlePath">Absolute path to a prepared Themis bundle.</param>
/// <param name="ShowHelp">Indicates that usage text should be shown without running inference.</param>
public sealed record CommandLineArguments(string BundlePath, bool ShowHelp)
{
    /// <summary>Tries to parse sample command-line arguments.</summary>
    /// <param name="args">Arguments supplied to the application.</param>
    /// <param name="parsed">Parsed arguments when the invocation is valid.</param>
    /// <param name="error">Actionable validation error when parsing fails.</param>
    /// <returns><see langword="true"/> when the invocation is valid; otherwise, <see langword="false"/>.</returns>
    public static bool TryParse(
        IReadOnlyList<string> args,
        out CommandLineArguments parsed,
        out string error)
    {
        ArgumentNullException.ThrowIfNull(args);

        if (args.Count is 1 && args[0] is "--help" or "-h")
        {
            parsed = new(string.Empty, true);
            error = string.Empty;
            return true;
        }

        string[] candidates = args.Count is 1 && !args[0].StartsWith("-", StringComparison.Ordinal)
            ? [args[0]]
            : args.Count is 2 && args[0] is "--bundle"
                ? [args[1]]
                : [];

        if (candidates.Length != 1 || string.IsNullOrWhiteSpace(candidates[0]))
        {
            parsed = new(string.Empty, false);
            error = "Specify one absolute bundle path or use --bundle <absolute-path>.";
            return false;
        }

        if (!Path.IsPathFullyQualified(candidates[0]))
        {
            parsed = new(string.Empty, false);
            error = "The bundle path must be absolute.";
            return false;
        }

        parsed = new(Path.GetFullPath(candidates[0]), false);
        error = string.Empty;
        return true;
    }

    /// <summary>Gets stable help text for the sample.</summary>
    /// <returns>Usage text containing both accepted bundle-path forms.</returns>
    public static string GetHelpText() =>
        """
        Usage:
          dotnet run --project .\examples\Themis.LocalOnnx -- <absolute-bundle-path>
          dotnet run --project .\examples\Themis.LocalOnnx -- --bundle <absolute-bundle-path>

        The bundle must already contain a Themis-compatible manifest, ONNX model, and tokenizer.
        This sample never downloads, packs, or changes model files.
        """;
}
