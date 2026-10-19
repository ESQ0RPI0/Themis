using System.Reflection;
using Themis.Common.Exceptions;

namespace Themis.Common.Attributes;

/// <summary>Discovers and validates Engine mapping attributes on input types and members.</summary>
internal sealed class MappingAttributeInspector
{
    /// <summary>Gets the permissive attributes associated with an input type and member.</summary>
    /// <param name="inputType">Input type to inspect.</param>
    /// <param name="member">Optional member to inspect within the input type.</param>
    /// <returns>The applicable permissive attributes.</returns>
    public IReadOnlyList<PermissiveAttribute> GetAttributes(Type inputType, MemberInfo? member = null)
    {
        ArgumentNullException.ThrowIfNull(inputType);
        if (member is not null && member.DeclaringType is not null && !member.DeclaringType.IsAssignableFrom(inputType))
            throw new ArgumentException($"Member '{member.Name}' does not belong to '{inputType.FullName}'.", nameof(member));

        if (inputType.IsDefined(typeof(IgnoreAttribute), true))
            throw new ThemisMappingException($"Mapping is ignored for input type '{inputType.FullName}'.");
        if (member?.IsDefined(typeof(IgnoreAttribute), true) is true)
            throw new ThemisMappingException($"Mapping is ignored for member '{member.Name}'.");

        var typeAttributes = inputType.GetCustomAttributes<PermissiveAttribute>(true);
        var memberAttributes = member?.GetCustomAttributes<PermissiveAttribute>(true) ?? [];
        var attributes = typeAttributes.Concat(memberAttributes).ToArray();
        if (attributes.Length == 0)
            throw new ThemisMappingException(
                $"Input type '{inputType.FullName}' or member '{member?.Name}' must have a permissive mapping attribute.");
        return attributes;
    }

    /// <summary>Checks whether prior decision results must be included in later mapped requests.</summary>
    /// <param name="inputType">Input type to inspect.</param>
    /// <returns><see langword="true"/> when the type requests accumulated decision context.</returns>
    public bool IncludesPreviousResults(Type inputType)
    {
        ArgumentNullException.ThrowIfNull(inputType);
        return inputType.IsDefined(typeof(IncludePreviousResultsAttribute), true);
    }

    /// <summary>Gets the repetition count declared on a mapped member.</summary>
    /// <param name="member">Mapped property or field.</param>
    /// <returns>The configured count, or one when no repeat rule is declared.</returns>
    public int GetRepetitionCount(MemberInfo member)
    {
        ArgumentNullException.ThrowIfNull(member);
        if (member.IsDefined(typeof(IgnoreAttribute), true))
            throw new ThemisMappingException($"Mapping is ignored for member '{member.Name}'.");
        return member.GetCustomAttribute<RepeatAndAverageAttribute>(true)?.Repetitions ?? 1;
    }

    /// <summary>Gets the aliases declared on the input type and mapped member.</summary>
    /// <param name="inputType">Input type to inspect.</param>
    /// <param name="member">Mapped member.</param>
    /// <returns>The declared aliases, with member aliases taking precedence over type aliases.</returns>
    public IReadOnlyList<string> GetKeys(Type inputType, MemberInfo member)
    {
        ArgumentNullException.ThrowIfNull(inputType);
        ArgumentNullException.ThrowIfNull(member);
        var memberKeys = GetDeclaredKeys(member.GetCustomAttributes<PermissiveAttribute>(true));
        return memberKeys.Length > 0
            ? memberKeys
            : GetDeclaredKeys(inputType.GetCustomAttributes<PermissiveAttribute>(true));
    }

    private static string[] GetDeclaredKeys(IEnumerable<PermissiveAttribute> attributes)
    {
        var keys = new List<string>();
        foreach (var attribute in attributes)
        {
            if (attribute.Keys is null || attribute.Keys.Any(string.IsNullOrWhiteSpace))
                throw new ThemisMappingException("Permissive attribute keys cannot be null or empty.");
            keys.AddRange(attribute.Keys.Select(static key => key.Trim()));
        }

        return keys.Distinct(StringComparer.Ordinal).ToArray();
    }
}
