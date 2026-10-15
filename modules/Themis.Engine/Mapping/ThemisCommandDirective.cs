namespace Themis.Engine.Mapping;

/// <summary>Controls whether a command continues enumerating its current input sequence.</summary>
public enum ThemisCommandDirective
{
    /// <summary>Continue processing the current input sequence.</summary>
    Continue,

    /// <summary>Stop the current input sequence and proceed to the next queued command.</summary>
    BreakCurrentSequence
}
