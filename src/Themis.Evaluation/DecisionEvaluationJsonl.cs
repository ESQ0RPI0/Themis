using System.Runtime.CompilerServices;
using Themis.Common;
using Themis.Common.Interfaces;

namespace Themis.Evaluation;

/// <summary>Reads versioned evaluation cases from a line-delimited JSON stream.</summary>
public static class DecisionEvaluationJsonl
{
    /// <summary>Reads versioned cases using Themis' default JSON settings.</summary>
    /// <param name="reader">Text reader for the JSONL dataset.</param>
    /// <param name="cancellationToken">Token used to cancel reading.</param>
    /// <returns>Validated cases in file order.</returns>
    public static IAsyncEnumerable<DecisionEvaluationCase> ReadAsync(
        TextReader reader,
        CancellationToken cancellationToken = default) =>
        ReadAsync(reader, JsonWrapper.ForDefaults(System.Text.Json.JsonSerializerDefaults.Web), cancellationToken);

    /// <summary>Reads non-empty lines as independently validated evaluation cases.</summary>
    /// <param name="reader">Text reader for the JSONL dataset.</param>
    /// <param name="json">JSON wrapper used to deserialize each record.</param>
    /// <param name="cancellationToken">Token used to cancel reading.</param>
    /// <returns>Validated cases in file order.</returns>
    public static async IAsyncEnumerable<DecisionEvaluationCase> ReadAsync(
        TextReader reader,
        IJsonWrapper json,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(json);
        var lineNumber = 0;
        while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
        {
            lineNumber++;
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(line))
                continue;
            DecisionEvaluationCase evaluationCase;
            try
            {
                evaluationCase = json.Deserialize<DecisionEvaluationCase>(line);
            }
            catch (Exception exception) when (exception is System.Text.Json.JsonException or NotSupportedException)
            {
                throw new InvalidDataException($"Evaluation dataset line {lineNumber} is invalid JSON.", exception);
            }

            try
            {
                evaluationCase.Validate();
            }
            catch (InvalidDataException exception)
            {
                throw new InvalidDataException($"Evaluation dataset line {lineNumber} is invalid: {exception.Message}", exception);
            }
            yield return evaluationCase;
        }
    }
}
