namespace Themis.Common.Attributes;

/// <summary>Base for attributes that make a target available to Engine mapping rules.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Property | AttributeTargets.Field, AllowMultiple = true, Inherited = true)]
public abstract class PermissiveAttribute : Attribute
{
    /// <summary>Creates a permissive mapping attribute.</summary>
    protected PermissiveAttribute()
    {
    }

    /// <summary>Gets or sets optional mapping aliases associated with this target.</summary>
    public string[] Keys { get; set; } = [];
}
