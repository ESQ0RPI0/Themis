namespace Themis.Common.Exceptions;

/// <summary>Indicates that Themis configuration is missing, inconsistent, or unusable.</summary>
public sealed class ThemisConfigurationException : ThemisException
{
    /// <summary>Initializes a new instance of the <see cref="ThemisConfigurationException"/> class.</summary>
    public ThemisConfigurationException()
    {
    }

    /// <summary>Initializes a new instance with a message describing the configuration failure.</summary>
    /// <param name="message">Description of the configuration failure.</param>
    public ThemisConfigurationException(string? message) : base(message)
    {
    }

    /// <summary>Initializes a new instance with a message and originating exception.</summary>
    /// <param name="message">Description of the configuration failure.</param>
    /// <param name="innerException">Exception that caused this failure.</param>
    public ThemisConfigurationException(string? message, Exception? innerException)
        : base(message, innerException)
    {
    }
}
