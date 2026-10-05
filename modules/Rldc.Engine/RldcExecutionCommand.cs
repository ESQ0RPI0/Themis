using Rldc.Engine.Interfaces;

namespace Rldc.Engine;

/// <summary>Represents one input sequence and its mapping scenario.</summary>
internal sealed class RldcExecutionCommand<TInput> : IRldcExecutionCommand<TInput>
{
    private int _breakRequested;

    /// <summary>Creates a command for an input sequence.</summary>
    /// <param name="inputs">Input sequence consumed by the processor.</param>
    /// <param name="key">Optional mapping scenario key.</param>
    public RldcExecutionCommand(IEnumerable<TInput> inputs, string? key = null)
    {
        Inputs = inputs ?? throw new ArgumentNullException(nameof(inputs));
        Key = string.IsNullOrWhiteSpace(key) ? null : key.Trim();
    }

    /// <inheritdoc />
    public IEnumerable<TInput> Inputs { get; }

    /// <inheritdoc />
    public string? Key { get; }

    /// <inheritdoc />
    public bool IsBreakRequested => Volatile.Read(ref _breakRequested) != 0;

    /// <inheritdoc />
    public void BreakCurrentSequence() => Interlocked.Exchange(ref _breakRequested, 1);
}
