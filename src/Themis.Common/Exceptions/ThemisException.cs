namespace Themis.Common.Exceptions;

/// <summary>Base exception for invalid-operation failures raised by Themis.</summary>
public class ThemisException : InvalidOperationException
{
    /// <summary>Initializes a new instance of the <see cref="ThemisException"/> class.</summary>
    public ThemisException()
    {
    }

    /// <summary>Initializes a new instance with a message describing the failure.</summary>
    /// <param name="message">Description of the failure.</param>
    public ThemisException(string? message) : base(message)
    {
    }

    /// <summary>Initializes a new instance with a message and originating exception.</summary>
    /// <param name="message">Description of the failure.</param>
    /// <param name="innerException">Exception that caused this failure.</param>
    public ThemisException(string? message, Exception? innerException) : base(message, innerException)
    {
    }
}
