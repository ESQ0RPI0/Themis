namespace Themis.Common.Exceptions;

/// <summary>Indicates that a Themis mapping definition or mapping operation is invalid.</summary>
public sealed class ThemisMappingException : ThemisException
{
    /// <summary>Initializes a new instance of the <see cref="ThemisMappingException"/> class.</summary>
    public ThemisMappingException()
    {
    }

    /// <summary>Initializes a new instance with a message describing the mapping failure.</summary>
    /// <param name="message">Description of the mapping failure.</param>
    public ThemisMappingException(string? message) : base(message)
    {
    }

    /// <summary>Initializes a new instance with a message and originating exception.</summary>
    /// <param name="message">Description of the mapping failure.</param>
    /// <param name="innerException">Exception that caused this failure.</param>
    public ThemisMappingException(string? message, Exception? innerException)
        : base(message, innerException)
    {
    }
}
