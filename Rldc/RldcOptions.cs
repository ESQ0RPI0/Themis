namespace Rldc;
public sealed class RldcOptions
{
    public string DefaultModel { get; set; } = "deterministic";
    public int ModelCacheCapacity { get; set; } = 4;
    public bool AutoTaskDetection { get; set; }
}
