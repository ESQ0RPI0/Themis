using System.Text.Json.Serialization;
using Themis.Common;

namespace Themis.Common.Requests;

/// <summary>Represents InferenceRequest data exchanged by the library.</summary>
/// <param name="Model">Gets the Model value.</param>
/// <param name="Messages">Gets the Messages value.</param>
/// <param name="Options">Gets the Options value.</param>
/// <param name="Tools">Optional tools available to the model.</param>
/// <param name="ResponseFormat">Optional structured response format.</param>
public sealed record InferenceRequest(
    [property: JsonPropertyName("model")] string Model,
    [property: JsonPropertyName("messages")] IReadOnlyList<ChatMessage> Messages,
    [property: JsonPropertyName("options")] InferenceOptions Options,
    [property: JsonPropertyName("tools")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<InferenceTool>? Tools = null,
    [property: JsonPropertyName("responseFormat")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    InferenceResponseFormat? ResponseFormat = null
)
{
    /// <summary>Creates a request with the original model, messages, and options contract.</summary>
    /// <param name="Model">Model identifier.</param>
    /// <param name="Messages">Messages to send to the provider.</param>
    /// <param name="Options">Generation options.</param>
    public InferenceRequest(string Model, IReadOnlyList<ChatMessage> Messages, InferenceOptions Options)
        : this(Model, Messages, Options, null, null)
    {
    }

    /// <summary>Deconstructs the original request members.</summary>
    /// <param name="Model">Model identifier.</param>
    /// <param name="Messages">Messages sent to the provider.</param>
    /// <param name="Options">Generation options.</param>
    public void Deconstruct(
        out string Model,
        out IReadOnlyList<ChatMessage> Messages,
        out InferenceOptions Options)
    {
        Model = this.Model;
        Messages = this.Messages;
        Options = this.Options;
    }
}
