using Themis.Common;
using Themis.Common.Responses;

namespace Themis.Core;

/// <summary>Contains the outcome for one item in a decision inference batch.</summary>
public sealed record DecisionInferenceBatchItemResult
{
    internal DecisionInferenceBatchItemResult(
        int index,
        RoutingMetadata routing,
        DecisionResponse? response,
        Exception? error)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentNullException.ThrowIfNull(routing);
        if ((response is null) == (error is null))
            throw new ArgumentException("Exactly one of response or error must be provided.");

        Index = index;
        Routing = routing;
        Response = response;
        Error = error;
    }

    /// <summary>Gets the zero-based position of the input in the batch.</summary>
    public int Index { get; }

    /// <summary>Gets the routing metadata selected for the input.</summary>
    public RoutingMetadata Routing { get; }

    /// <summary>Gets the response when inference succeeded.</summary>
    public DecisionResponse? Response { get; }

    /// <summary>Gets the request-specific error when inference failed.</summary>
    public Exception? Error { get; }

    /// <summary>Gets whether inference succeeded for this item.</summary>
    public bool IsSuccess => Error is null;
}
