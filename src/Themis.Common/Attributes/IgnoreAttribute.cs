namespace Themis.Common.Attributes;

/// <summary>Prevents Engine mapping operations on the decorated type or member.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Property | AttributeTargets.Field, Inherited = true)]
public sealed class IgnoreAttribute : Attribute;
