using System.Linq.Expressions;
using System.Reflection;
using Rldc.Common;
using Rldc.Common.Attributes;

namespace Rldc.Engine.Mapping;

/// <summary>Builds and incrementally registers member mappings for a named input scenario.</summary>
/// <typeparam name="TInput">Input model type.</typeparam>
public sealed class RldcMapperBuilder<TInput>
{
    private readonly RldcMappingRegistry _registry;
    private readonly string _key;
    private readonly MappingAttributeInspector _inspector;

    internal RldcMapperBuilder(
        RldcMappingRegistry registry,
        string key,
        MappingAttributeInspector inspector)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        _key = key.Trim();
        _inspector = inspector ?? throw new ArgumentNullException(nameof(inspector));
        if (typeof(TInput).IsDefined(typeof(IgnoreAttribute), true))
            throw new InvalidOperationException($"Mapping is ignored for input type '{typeof(TInput).FullName}'.");
    }

    /// <summary>Selects a property or field to configure for this scenario.</summary>
    /// <typeparam name="TMember">The selected member's value type.</typeparam>
    /// <param name="selector">Expression selecting a direct property or field.</param>
    /// <returns>A builder for the selected member's mapping scenario and checks.</returns>
    public RldcMemberMappingBuilder<TInput, TMember> ForMember<TMember>(
        Expression<Func<TInput, TMember>> selector)
    {
        ArgumentNullException.ThrowIfNull(selector);
        var member = GetMember(selector.Body);
        _inspector.GetAttributes(typeof(TInput), member);
        return new RldcMemberMappingBuilder<TInput, TMember>(
            this,
            member,
            selector.Compile());
    }

    internal void Complete<TMember>(
        MemberInfo member,
        Func<TInput, TMember> getValue,
        Func<TInput, TMember, RldcMappingContext, IServiceProvider, RldcMappingContract<TInput>> map,
        Func<TInput, TMember, RldcMappingContext, Func<IServiceProvider, IReadOnlyList<DecisionAnswer>, CancellationToken, ValueTask<bool>>>? preHandling,
        Func<TInput, TMember, RldcMappingContext, Func<RldcMappingResult<TInput>, IServiceProvider, IReadOnlyList<DecisionAnswer>, CancellationToken, ValueTask<RldcCommandDirective>>>? postHandling)
    {
        var mapping = new RldcMemberMapping<TInput>(
            member,
            (input, context, serviceProvider) =>
            {
                var value = getValue(input);
                var contract = map(input, value, context, serviceProvider)
                    ?? throw new InvalidOperationException("A mapping scenario returned a null contract.");
                var resolvedPreHandling = preHandling?.Invoke(input, value, context)
                    ?? (preHandling is null ? null : throw new InvalidOperationException("A pre-handling factory returned null."));
                var resolvedPostHandling = postHandling?.Invoke(input, value, context)
                    ?? (postHandling is null ? null : throw new InvalidOperationException("A post-handling factory returned null."));
                return new RldcMappedDecision<TInput>(contract.WithHandling(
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

/// <summary>Configures and completes the mapping contract for one selected input member.</summary>
/// <typeparam name="TInput">Input object type.</typeparam>
/// <typeparam name="TMember">Selected member value type.</typeparam>
public sealed class RldcMemberMappingBuilder<TInput, TMember>
{
    private readonly RldcMapperBuilder<TInput> _builder;
    private readonly MemberInfo _member;
    private readonly Func<TInput, TMember> _getValue;
    private Func<TInput, TMember, RldcMappingContext, IServiceProvider, RldcMappingContract<TInput>>? _map;
    private Func<TInput, TMember, RldcMappingContext, Func<IServiceProvider, IReadOnlyList<DecisionAnswer>, CancellationToken, ValueTask<bool>>>? _preHandling;
    private Func<TInput, TMember, RldcMappingContext, Func<RldcMappingResult<TInput>, IServiceProvider, IReadOnlyList<DecisionAnswer>, CancellationToken, ValueTask<RldcCommandDirective>>>? _postHandling;
    private bool _completed;

    internal RldcMemberMappingBuilder(
        RldcMapperBuilder<TInput> builder,
        MemberInfo member,
        Func<TInput, TMember> getValue)
    {
        _builder = builder;
        _member = member;
        _getValue = getValue;
    }

    /// <summary>Selects the request scenario for this member without resolving scoped services.</summary>
    /// <param name="map">Function that creates the mapping contract for the current input.</param>
    /// <returns>This member builder for configuring handling checks.</returns>
    public RldcMemberMappingBuilder<TInput, TMember> Map(
        Func<TInput, TMember, RldcMappingContext, RldcMappingContract<TInput>> map)
    {
        ArgumentNullException.ThrowIfNull(map);
        EnsureCanConfigureScenario();
        _map = (input, value, context, _) => map(input, value, context);
        return this;
    }

    /// <summary>Selects the request scenario with services from the active processing scope.</summary>
    /// <param name="map">Function that creates the mapping contract for the current input.</param>
    /// <returns>This member builder for configuring handling checks.</returns>
    public RldcMemberMappingBuilder<TInput, TMember> Map(
        Func<TInput, TMember, RldcMappingContext, IServiceProvider, RldcMappingContract<TInput>> map)
    {
        ArgumentNullException.ThrowIfNull(map);
        EnsureCanConfigureScenario();
        _map = map;
        return this;
    }

    /// <summary>Sets a pre-handling check for this member's completed contract.</summary>
    /// <param name="preHandling">Check receiving scoped services, prior answers, and a cancellation token.</param>
    /// <returns>This member builder for further configuration.</returns>
    public RldcMemberMappingBuilder<TInput, TMember> PreHandling(
        Func<IServiceProvider, IReadOnlyList<DecisionAnswer>, CancellationToken, ValueTask<bool>> preHandling)
    {
        ArgumentNullException.ThrowIfNull(preHandling);
        EnsureCanConfigure();
        if (_preHandling is not null)
            throw new InvalidOperationException("A pre-handling check has already been configured.");
        _preHandling = (_, _, _) => preHandling;
        return this;
    }

    /// <summary>Sets a pre-handling check factory with access to the current input and member value.</summary>
    /// <param name="preHandling">Factory for a check receiving scoped services, prior answers, and cancellation.</param>
    /// <returns>This member builder for further configuration.</returns>
    public RldcMemberMappingBuilder<TInput, TMember> PreHandling(
        Func<TInput, TMember, RldcMappingContext, Func<IServiceProvider, IReadOnlyList<DecisionAnswer>, CancellationToken, ValueTask<bool>>> preHandling)
    {
        ArgumentNullException.ThrowIfNull(preHandling);
        EnsureCanConfigure();
        if (_preHandling is not null)
            throw new InvalidOperationException("A pre-handling check has already been configured.");
        _preHandling = preHandling;
        return this;
    }

    /// <summary>Sets a post-handling check for this member's completed contract.</summary>
    /// <param name="postHandling">Check receiving the result, scoped services, current answers, and cancellation token.</param>
    /// <returns>This member builder for further configuration.</returns>
    public RldcMemberMappingBuilder<TInput, TMember> PostHandling(
        Func<RldcMappingResult<TInput>, IServiceProvider, IReadOnlyList<DecisionAnswer>, CancellationToken, ValueTask<RldcCommandDirective>> postHandling)
    {
        ArgumentNullException.ThrowIfNull(postHandling);
        EnsureCanConfigure();
        if (_postHandling is not null)
            throw new InvalidOperationException("A post-handling check has already been configured.");
        _postHandling = (_, _, _) => postHandling;
        return this;
    }

    /// <summary>Sets a post-handling check factory with access to the current input and member value.</summary>
    /// <param name="postHandling">Factory for a check receiving the result, scoped services, answers, and cancellation.</param>
    /// <returns>This member builder for further configuration.</returns>
    public RldcMemberMappingBuilder<TInput, TMember> PostHandling(
        Func<TInput, TMember, RldcMappingContext, Func<RldcMappingResult<TInput>, IServiceProvider, IReadOnlyList<DecisionAnswer>, CancellationToken, ValueTask<RldcCommandDirective>>> postHandling)
    {
        ArgumentNullException.ThrowIfNull(postHandling);
        EnsureCanConfigure();
        if (_postHandling is not null)
            throw new InvalidOperationException("A post-handling check has already been configured.");
        _postHandling = postHandling;
        return this;
    }

    /// <summary>Saves the configured contract factory for this member under the scenario key.</summary>
    /// <returns>The named mapping builder, ready to configure another member.</returns>
    public RldcMapperBuilder<TInput> Complete()
    {
        EnsureCanConfigure();
        if (_map is null)
            throw new InvalidOperationException("Select a mapping scenario before completing the member.");

        _builder.Complete(_member, _getValue, _map, _preHandling, _postHandling);
        _completed = true;
        return _builder;
    }

    private void EnsureCanConfigureScenario()
    {
        EnsureCanConfigure();
        if (_map is not null)
            throw new InvalidOperationException("A mapping scenario has already been selected.");
    }

    private void EnsureCanConfigure()
    {
        if (_completed)
            throw new InvalidOperationException("A completed member mapping cannot be changed.");
    }
}
