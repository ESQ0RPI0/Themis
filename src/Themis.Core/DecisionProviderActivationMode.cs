namespace Themis.Core;

/// <summary>Controls when a decision provider instance is created.</summary>
public enum DecisionProviderActivationMode
{
    /// <summary>Initialize when the first inference request arrives; this is the default.</summary>
    FirstUse,

    /// <summary>Initialize when the host calls <see cref="IDecisionProviderLifecycle.StartAsync"/>.</summary>
    Startup,

    /// <summary>Initialize only when the host calls an explicit lifecycle method.</summary>
    Explicit
}
