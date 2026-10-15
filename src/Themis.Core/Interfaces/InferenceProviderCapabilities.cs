namespace Themis.Core.Interfaces;

/// <summary>Describes optional capabilities supported by a conversational inference provider.</summary>
/// <param name="SupportsTools">Whether the provider accepts tools and returns tool calls.</param>
/// <param name="SupportsStructuredOutput">Whether the provider accepts JSON response formats.</param>
/// <param name="SupportsStreaming">Whether the provider streams incremental response updates.</param>
public sealed record InferenceProviderCapabilities(
    bool SupportsTools = false,
    bool SupportsStructuredOutput = false,
    bool SupportsStreaming = false)
{
    /// <summary>Gets a capability set containing no optional features.</summary>
    public static InferenceProviderCapabilities None { get; } = new();
}
