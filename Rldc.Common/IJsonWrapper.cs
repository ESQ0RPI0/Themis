namespace Rldc.Common;

public interface IJsonWrapper
{
    string Serialize<T>(T value);
    T Deserialize<T>(string json);
}
