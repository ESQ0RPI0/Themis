namespace Themis.Engine;

/// <summary>Controls optional behavior provided by Themis Engine.</summary>
public sealed class ThemisEngineOptions
{
    /// <summary>Gets or sets whether stored decision definitions are included in mapping execution.</summary>
    public bool EnableStoredDecisionMappings { get; set; }
}
