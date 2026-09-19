using System.Text.Json;

namespace Rldc.Common;

public sealed class JsonWrapper : IJsonWrapper
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    public string Serialize<T>(T value) => JsonSerializer.Serialize(value ?? throw new ArgumentNullException(nameof(value)), Options);
    public T Deserialize<T>(string json) => JsonSerializer.Deserialize<T>(json ?? throw new ArgumentNullException(nameof(json)), Options) ?? throw new JsonException();
}
