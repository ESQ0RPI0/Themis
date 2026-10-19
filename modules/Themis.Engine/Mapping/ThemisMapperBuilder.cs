using System.Linq.Expressions;
using System.Reflection;
using Themis.Common;
using Themis.Common.Attributes;
using Themis.Common.Exceptions;

namespace Themis.Engine.Mapping;

/// <summary>Builds and incrementally registers member mappings for a named input scenario.</summary>
/// <typeparam name="TInput">Input model type.</typeparam>
public sealed class ThemisMapperBuilder<TInput>
{
    private readonly ThemisMappingRegistry _registry;
    private readonly string _key;
    private readonly MappingAttributeInspector _inspector;

    internal ThemisMapperBuilder(
        ThemisMappingRegistry registry,
        string key,
        MappingAttributeInspector inspector)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        _key = key.Trim();
        _inspector = inspector ?? throw new ArgumentNullException(nameof(inspector));
        if (typeof(TInput).IsDefined(typeof(IgnoreAttribute), true))
            throw new ThemisMappingException($"Mapping is ignored for input type '{typeof(TInput).FullName}'.");
    }

    /// <summary>Selects a property or field to configure for this scenario.</summary>
    /// <typeparam name="TMember">The selected member's value type.</typeparam>
    /// <param name="selector">Expression selecting a direct property or field.</param>
    /// <returns>A builder for the selected member's mapping scenario and checks.</returns>
    public ThemisMemberMappingBuilder<TInput, TMember> ForMember<TMember>(
        Expression<Func<TInput, TMember>> selector)
    {
        ArgumentNullException.ThrowIfNull(selector);
        var member = GetMember(selector.Body);
        _inspector.GetAttributes(typeof(TInput), member);
        return new ThemisMemberMappingBuilder<TInput, TMember>(
            this,
            member,
            selector.Compile());
    }

    internal void Complete<TMember>(
        MemberInfo member,
        Func<TInput, TMember> getValue,
        Func<TInput, TMember, ThemisMappingContext, IServiceProvider, ThemisMappingContract<TInput>> map,
        Func<TInput, TMember, ThemisMappingContext, Func<IServiceProvider, IReadOnlyList<DecisionAnswer>, CancellationToken, ValueTask<bool>>>? preHandling,
        Func<TInput, TMember, ThemisMappingContext, Func<ThemisMappingResult<TInput>, IServiceProvider, IReadOnlyList<DecisionAnswer>, CancellationToken, ValueTask<ThemisCommandDirective>>>? postHandling)
    {
        var mapping = new ThemisMemberMapping<TInput>(
            member,
            (input, context, serviceProvider) =>
            {
                var value = getValue(input);
                var contract = map(input, value, context, serviceProvider)
                    ?? throw new ThemisMappingException("A mapping scenario returned a null contract.");
                var resolvedPreHandling = preHandling?.Invoke(input, value, context)
                    ?? (preHandling is null ? null : throw new ThemisMappingException("A pre-handling factory returned null."));
                var resolvedPostHandling = postHandling?.Invoke(input, value, context)
                    ?? (postHandling is null ? null : throw new ThemisMappingException("A post-handling factory returned null."));
                return new ThemisMappedDecision<TInput>(contract.WithHandling(
                    resolvedPreHandling,
                    resolvedPostHandling).BindTargetMember(member));
            });
        _registry.Register(_key, mapping);
    }

    private static MemberInfo GetMember(Expression expression)
    {
        while (expression is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } unary)
            expression = unary.Operand;
        if (expression is not MemberExpression { Member: PropertyInfo or FieldInfo } member ||
            member.Expression is not ParameterExpression parameter ||
            parameter.Type != typeof(TInput))
        {
            throw new ArgumentException("The selector must reference a direct property or field.", nameof(expression));
        }

        return member.Member;
    }
}
