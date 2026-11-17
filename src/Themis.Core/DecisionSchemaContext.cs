namespace Themis.Core;

/// <summary>Contains typed input and per-call routing values for a hand-written schema.</summary>
/// <typeparam name="TInput">Application-owned state type serialized by the typed facade.</typeparam>
/// <param name="State">Application state supplied to inference.</param>
/// <param name="Model">Optional model override.</param>
/// <param name="ProviderKey">Optional keyed provider registration.</param>
/// <param name="Task">Optional task identifier.</param>
/// <param name="Language">Optional language hint.</param>
/// <param name="Extras">Optional namespaced provider context serialized by the typed facade.</param>
public sealed record DecisionSchemaContext<TInput>(
    TInput State,
    string? Model = null,
    string? ProviderKey = null,
    string? Task = null,
    string? Language = null,
    object? Extras = null);
