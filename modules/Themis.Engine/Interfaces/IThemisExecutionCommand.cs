namespace Themis.Engine.Interfaces;

/// <summary>Provides the input sequence and mapping context consumed by a processor.</summary>
/// <typeparam name="TInput">Input object type.</typeparam>
internal interface IThemisExecutionCommand<TInput>
{
    /// <summary>Gets the input sequence consumed by the processor.</summary>
    IEnumerable<TInput> Inputs { get; }

    /// <summary>Gets the optional mapping scenario key.</summary>
    string? Key { get; }

    /// <summary>Gets whether the current input sequence has been stopped.</summary>
    bool IsBreakRequested { get; }

    /// <summary>Stops enumeration of this command's current input sequence.</summary>
    void BreakCurrentSequence();
}
