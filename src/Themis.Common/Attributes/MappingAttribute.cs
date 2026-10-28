namespace Themis.Common.Attributes;

/// <summary>Makes a type or member available to direct Engine mapping.</summary>
public sealed class MappingAttribute : PermissiveAttribute
{
    /// <summary>Creates a mapping attribute without a preferred key.</summary>
    public MappingAttribute()
    {
    }

    /// <summary>Creates a mapping attribute with preferred mapping keys.</summary>
    /// <param name="keys">Mapping aliases associated with the target.</param>
    public MappingAttribute(params string[] keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        if (keys.Any(string.IsNullOrWhiteSpace))
            throw new ArgumentException("Mapping keys cannot be empty.", nameof(keys));
        Keys = keys;
    }
}
