namespace Themis.Core.Interfaces;

/// <summary>Resolves model identifiers to inference providers.</summary>
public interface IModelRouter
{
    /// <summary>Resolves a model identifier.</summary>
    /// <param name="model">Model identifier to resolve.</param>
    /// <returns>The selected inference provider.</returns>
    IInferenceProvider Resolve(string model);
}
