namespace Themis.Common.Attributes;

/// <summary>Includes prior decisions from the current handler call in later requests.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = true)]
public sealed class IncludePreviousResultsAttribute : PermissiveAttribute;
