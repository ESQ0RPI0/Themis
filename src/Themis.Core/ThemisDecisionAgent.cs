using System.Diagnostics;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Core.Interfaces;

namespace Themis.Core;

/// <summary>Runs decision inference against a configured model.</summary>
public sealed class ThemisDecisionAgent
{
    private readonly IDecisionInferenceProvider _provider;

    /// <summary>Creates an agent for a model and inference provider.</summary>
    /// <param name="model">Model identifier used for inference.</param>
    /// <param name="provider">Provider used to evaluate decision requests.</param>
    public ThemisDecisionAgent(string model, IDecisionInferenceProvider provider)
    {
        Model = string.IsNullOrWhiteSpace(model)
            ? throw new ArgumentException("A model is required.", nameof(model))
            : model;
        _provider = provider ?? throw new ArgumentNullException(nameof(provider));
    }

    /// <summary>Gets the model identifier used by this agent.</summary>
    public string Model { get; }

    /// <summary>Evaluates a decision request with the configured model.</summary>
    /// <param name="request">Decision request to evaluate.</param>
    /// <param name="cancellationToken">Token used to cancel inference.</param>
    /// <returns>The decision response produced by the provider.</returns>
    public Task<DecisionResponse> PredictAsync(DecisionRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return InferWithDiagnosticsAsync(request, cancellationToken);
    }

    private async Task<DecisionResponse> InferWithDiagnosticsAsync(
        DecisionRequest request,
        CancellationToken cancellationToken)
    {
        using var activity = DecisionInferenceDiagnostics.ActivitySource.StartActivity("decision.inference");
        try
        {
            var response = await _provider.InferAsync(request, Model, cancellationToken).ConfigureAwait(false);
            DecisionInferenceDiagnostics.RecordProviderCall("success");
            activity?.SetTag("outcome", "success");
            return response;
        }
        catch (OperationCanceledException)
        {
            DecisionInferenceDiagnostics.RecordProviderCall("canceled");
            activity?.SetTag("outcome", "canceled");
            activity?.SetStatus(ActivityStatusCode.Error, "canceled");
            throw;
        }
        catch (Exception)
        {
            DecisionInferenceDiagnostics.RecordProviderCall("failure");
            activity?.SetTag("outcome", "failure");
            activity?.SetStatus(ActivityStatusCode.Error);
            throw;
        }
    }
}
