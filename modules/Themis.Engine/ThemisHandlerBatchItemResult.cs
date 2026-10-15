namespace Themis.Engine;

/// <summary>Contains the processing outcome for one independent Engine batch item.</summary>
/// <typeparam name="TInput">Input type processed by the handler.</typeparam>
public sealed record ThemisHandlerBatchItemResult<TInput>
{
    internal ThemisHandlerBatchItemResult(
        int index,
        TInput input,
        ThemisHandlerResult<TInput>? result,
        Exception? error)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentNullException.ThrowIfNull(input);
        if ((result is null) == (error is null))
            throw new ArgumentException("Exactly one of result or error must be provided.");

        Index = index;
        Input = input;
        Result = result;
        Error = error;
    }

    /// <summary>Gets the zero-based position of the input in the batch.</summary>
    public int Index { get; }

    /// <summary>Gets the input processed for this item.</summary>
    public TInput Input { get; }

    /// <summary>Gets the detailed result when processing succeeded.</summary>
    public ThemisHandlerResult<TInput>? Result { get; }

    /// <summary>Gets the item-specific error when processing failed.</summary>
    public Exception? Error { get; }

    /// <summary>Gets whether processing succeeded for this item.</summary>
    public bool IsSuccess => Error is null;
}
