using Microsoft.ML.OnnxRuntime;

namespace Themis.Inference.Onnx;

/// <summary>Resolves and validates the RLCD tensor contract against ONNX graph metadata.</summary>
internal static class RlcdOnnxModelContractResolver
{
    /// <summary>Creates a graph-validated RLCD contract from configured names and calibration.</summary>
    /// <param name="session">The ONNX session exposing graph metadata.</param>
    /// <param name="settings">Resolved request and configuration values.</param>
    /// <param name="template">Optional per-model manifest overrides.</param>
    /// <param name="calibrationTemperature">Optional calibration temperatures from the model config.</param>
    /// <param name="calibrationTemperatureByOptions">Optional option-count calibration values from the model config.</param>
    /// <returns>The validated RLCD contract and auxiliary action output width.</returns>
    internal static (RlcdOnnxModelContract Contract, int ActionOutputWidth) Resolve(
        InferenceSession session,
        RlcdOnnxPackSettings settings,
        RlcdOnnxManifestTemplate? template,
        IReadOnlyList<double>? calibrationTemperature,
        IReadOnlyDictionary<string, double>? calibrationTemperatureByOptions)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(settings);
        var tokenIdsInput = ResolveContractName(
            template?.TokenIdsInput,
            settings.DefaultTokenIdsInput,
            "input_ids");
        var attentionMaskInput = ResolveContractName(
            template?.AttentionMaskInput,
            settings.DefaultAttentionMaskInput,
            "attention_mask");
        var markerPositionsInput = ResolveContractName(
            template?.MarkerPositionsInput,
            settings.DefaultMarkerPositionsInput,
            "marker_pos");
        var markerMaskInput = ResolveContractName(
            template?.MarkerMaskInput,
            settings.DefaultMarkerMaskInput,
            "marker_mask");
        var questionTypeInput = ResolveContractName(
            template?.QuestionTypeInput,
            settings.DefaultQuestionTypeInput,
            "qtype");
        string[] requiredInputs =
        [
            tokenIdsInput,
            attentionMaskInput,
            markerPositionsInput,
            markerMaskInput,
            questionTypeInput
        ];
        if (requiredInputs.Distinct(StringComparer.Ordinal).Count() != requiredInputs.Length)
            throw new InvalidDataException("RLCD ONNX input names must be distinct.");
        var missingInputs = requiredInputs.Where(input => !session.InputMetadata.ContainsKey(input)).ToArray();
        if (missingInputs.Length > 0)
            throw new InvalidDataException($"ONNX graph is missing RLCD inputs: {string.Join(", ", missingInputs)}.");
        if (session.OutputMetadata.Count == 0)
            throw new InvalidDataException("ONNX graph does not declare outputs.");

        var resolvedOutputNames = ResolveOutputNames(session.OutputMetadata.Keys.ToArray());
        var decisionLogitsOutput = ResolveContractName(
            template?.DecisionLogitsOutput,
            settings.DefaultDecisionLogitsOutput,
            resolvedOutputNames.DecisionLogitsOutput);
        var actionLogitsOutput = ResolveContractName(
            template?.ActionLogitsOutput,
            settings.DefaultActionLogitsOutput,
            resolvedOutputNames.ActionLogitsOutput);
        if (!session.OutputMetadata.ContainsKey(decisionLogitsOutput))
            throw new InvalidDataException(
                $"ONNX graph is missing configured decision output '{decisionLogitsOutput}'.");
        if (!session.OutputMetadata.ContainsKey(actionLogitsOutput))
            throw new InvalidDataException(
                $"ONNX graph is missing configured action output '{actionLogitsOutput}'.");

        var maxOptions = ResolveMaxOptions(
            settings.MaxOptions,
            session.InputMetadata[markerPositionsInput].Dimensions,
            session.InputMetadata[markerMaskInput].Dimensions,
            session.OutputMetadata[decisionLogitsOutput].Dimensions);
        return (
            new RlcdOnnxModelContract
            {
                TokenIdsInput = tokenIdsInput,
                AttentionMaskInput = attentionMaskInput,
                MarkerPositionsInput = markerPositionsInput,
                MarkerMaskInput = markerMaskInput,
                QuestionTypeInput = questionTypeInput,
                DecisionLogitsOutput = decisionLogitsOutput,
                ActionLogitsOutput = actionLogitsOutput,
                SequenceLength = settings.SequenceLength,
                MaxOptions = maxOptions,
                Temperature = template?.Temperature ?? calibrationTemperature,
                TemperatureByOptions = template?.TemperatureByOptions ?? calibrationTemperatureByOptions
            },
            ResolveActionLogitWidth(session, decisionLogitsOutput, actionLogitsOutput));
    }

    /// <summary>Resolves a contract name from a per-model template, configured default, or graph discovery.</summary>
    /// <param name="templateOverride">The optional per-model template value.</param>
    /// <param name="configuredDefault">The optional packer option value.</param>
    /// <param name="graphDefault">The discovered or conventional graph value.</param>
    /// <returns>The selected non-empty tensor name.</returns>
    internal static string ResolveContractName(
        string? templateOverride,
        string? configuredDefault,
        string graphDefault)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(graphDefault);
        return templateOverride ?? configuredDefault ?? graphDefault;
    }

    /// <summary>Caps the configured option count to the narrowest fixed RLCD tensor width.</summary>
    /// <param name="requestedMaxOptions">The requested maximum option count.</param>
    /// <param name="markerPositionDimensions">The marker positions input shape.</param>
    /// <param name="markerMaskDimensions">The marker mask input shape.</param>
    /// <param name="decisionLogitsDimensions">The decision output shape.</param>
    /// <returns>The validated maximum option count for the graph.</returns>
    internal static int ResolveMaxOptions(
        int requestedMaxOptions,
        IReadOnlyList<int> markerPositionDimensions,
        IReadOnlyList<int> markerMaskDimensions,
        IReadOnlyList<int> decisionLogitsDimensions)
    {
        if (requestedMaxOptions < 2)
            throw new ArgumentOutOfRangeException(
                nameof(requestedMaxOptions),
                "RLCD models must support at least two options.");
        ArgumentNullException.ThrowIfNull(markerPositionDimensions);
        ArgumentNullException.ThrowIfNull(markerMaskDimensions);
        ArgumentNullException.ThrowIfNull(decisionLogitsDimensions);

        var fixedWidths = new[]
        {
            GetSecondDimension(markerPositionDimensions, "marker positions"),
            GetSecondDimension(markerMaskDimensions, "marker mask"),
            GetSecondDimension(decisionLogitsDimensions, "decision logits")
        }.Where(static width => width > 0).ToArray();
        var modelMaxOptions = fixedWidths.Length == 0
            ? requestedMaxOptions
            : fixedWidths.Min();
        if (modelMaxOptions < 2)
            throw new InvalidDataException("The RLCD ONNX graph must support at least two decision options.");

        return Math.Min(requestedMaxOptions, modelMaxOptions);
    }

    /// <summary>Finds semantic RLCD output names and otherwise preserves legacy output ordering.</summary>
    /// <param name="outputNames">Names declared by the ONNX graph.</param>
    /// <returns>The decision logits and action logits output names.</returns>
    internal static (string DecisionLogitsOutput, string ActionLogitsOutput) ResolveOutputNames(
        IReadOnlyCollection<string> outputNames)
    {
        ArgumentNullException.ThrowIfNull(outputNames);
        if (outputNames.Count == 0)
            throw new InvalidDataException("ONNX graph does not declare outputs.");

        var actionOutput = outputNames.FirstOrDefault(static name =>
            name.Equals("act_logits", StringComparison.OrdinalIgnoreCase));
        var decisionOutput = outputNames.FirstOrDefault(static name =>
                                 name.Equals("logits", StringComparison.OrdinalIgnoreCase))
                             ?? outputNames.FirstOrDefault(name =>
                                 !name.Equals(actionOutput, StringComparison.Ordinal))
                             ?? outputNames.First();
        actionOutput ??= outputNames.FirstOrDefault(name =>
            !name.Equals(decisionOutput, StringComparison.Ordinal));
        actionOutput ??= decisionOutput;
        return (decisionOutput, actionOutput);
    }

    private static int ResolveActionLogitWidth(
        InferenceSession session,
        string decisionLogitsOutput,
        string actionOutput)
    {
        if (actionOutput.Equals(decisionLogitsOutput, StringComparison.Ordinal) ||
            !session.OutputMetadata.TryGetValue(actionOutput, out var metadata))
        {
            return 2;
        }

        if (!metadata.IsTensor ||
            metadata.Dimensions.Length != 2 ||
            metadata.Dimensions[1] > 0 && metadata.Dimensions[1] != 2)
        {
            throw new InvalidDataException(
                $"ONNX action output '{actionOutput}' must be a rank-2 tensor with two logits.");
        }

        return metadata.Dimensions[1] > 0 ? metadata.Dimensions[1] : 2;
    }

    private static int GetSecondDimension(IReadOnlyList<int> dimensions, string tensorName)
    {
        if (dimensions.Count < 2)
            throw new InvalidDataException($"RLCD tensor '{tensorName}' must have rank two or greater.");

        return dimensions[1];
    }
}
