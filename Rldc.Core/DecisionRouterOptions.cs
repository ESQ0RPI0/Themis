namespace Rldc.Core;
public sealed record DecisionRouterOptions(string DefaultModel = "english", bool AutoTaskDetection = false, int MaxLoaded = 1, string? DefaultLanguage = null);
