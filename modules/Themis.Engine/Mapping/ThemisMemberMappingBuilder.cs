using System.Reflection;
using Themis.Common;
using Themis.Common.Exceptions;

namespace Themis.Engine.Mapping;

/// <summary>Configures and completes the mapping contract for one selected input member.</summary>
/// <typeparam name="TInput">Input object type.</typeparam>
/// <typeparam name="TMember">Selected member value type.</typeparam>
public sealed class ThemisMemberMappingBuilder<TInput, TMember>
{
    private readonly ThemisMapperBuilder<TInput> _builder;
    private readonly MemberInfo _member;
    private readonly Func<TInput, TMember> _getValue;
    private Func<TInput, TMember, ThemisMappingContext, IServiceProvider, ThemisMappingContract<TInput>>? _map;
    private Func<TInput, TMember, ThemisMappingContext, Func<IServiceProvider, IReadOnlyList<DecisionAnswer>, CancellationToken, ValueTask<bool>>>? _preHandling;
    private Func<TInput, TMember, ThemisMappingContext, Func<ThemisMappingResult<TInput>, IServiceProvider, IReadOnlyList<DecisionAnswer>, CancellationToken, ValueTask<ThemisCommandDirective>>>? _postHandling;
    private bool _completed;

    internal ThemisMemberMappingBuilder(
        ThemisMapperBuilder<TInput> builder,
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
    public ThemisMemberMappingBuilder<TInput, TMember> Map(
        Func<TInput, TMember, ThemisMappingContext, ThemisMappingContract<TInput>> map)
    {
        ArgumentNullException.ThrowIfNull(map);
        EnsureCanConfigureScenario();
        _map = (input, value, context, _) => map(input, value, context);
        return this;
    }

    /// <summary>Selects the request scenario with services from the active processing scope.</summary>
    /// <param name="map">Function that creates the mapping contract for the current input.</param>
    /// <returns>This member builder for configuring handling checks.</returns>
    public ThemisMemberMappingBuilder<TInput, TMember> Map(
        Func<TInput, TMember, ThemisMappingContext, IServiceProvider, ThemisMappingContract<TInput>> map)
    {
        ArgumentNullException.ThrowIfNull(map);
        EnsureCanConfigureScenario();
        _map = map;
        return this;
    }

    /// <summary>Sets a pre-handling check for this member's completed contract.</summary>
    /// <param name="preHandling">Check receiving scoped services, prior answers, and a cancellation token.</param>
    /// <returns>This member builder for further configuration.</returns>
    public ThemisMemberMappingBuilder<TInput, TMember> PreHandling(
        Func<IServiceProvider, IReadOnlyList<DecisionAnswer>, CancellationToken, ValueTask<bool>> preHandling)
    {
        ArgumentNullException.ThrowIfNull(preHandling);
        EnsureCanConfigure();
        if (_preHandling is not null)
            throw new ThemisMappingException("A pre-handling check has already been configured.");
        _preHandling = (_, _, _) => preHandling;
        return this;
    }

    /// <summary>Sets a pre-handling check factory with access to the current input and member value.</summary>
    /// <param name="preHandling">Factory for a check receiving scoped services, prior answers, and cancellation.</param>
    /// <returns>This member builder for further configuration.</returns>
    public ThemisMemberMappingBuilder<TInput, TMember> PreHandling(
        Func<TInput, TMember, ThemisMappingContext, Func<IServiceProvider, IReadOnlyList<DecisionAnswer>, CancellationToken, ValueTask<bool>>> preHandling)
    {
        ArgumentNullException.ThrowIfNull(preHandling);
        EnsureCanConfigure();
        if (_preHandling is not null)
            throw new ThemisMappingException("A pre-handling check has already been configured.");
        _preHandling = preHandling;
        return this;
    }

    /// <summary>Sets a post-handling check for this member's completed contract.</summary>
    /// <param name="postHandling">Check receiving the result, scoped services, current answers, and cancellation token.</param>
    /// <returns>This member builder for further configuration.</returns>
    public ThemisMemberMappingBuilder<TInput, TMember> PostHandling(
        Func<ThemisMappingResult<TInput>, IServiceProvider, IReadOnlyList<DecisionAnswer>, CancellationToken, ValueTask<ThemisCommandDirective>> postHandling)
    {
        ArgumentNullException.ThrowIfNull(postHandling);
        EnsureCanConfigure();
        if (_postHandling is not null)
            throw new ThemisMappingException("A post-handling check has already been configured.");
        _postHandling = (_, _, _) => postHandling;
        return this;
    }

    /// <summary>Sets a post-handling check factory with access to the current input and member value.</summary>
    /// <param name="postHandling">Factory for a check receiving the result, scoped services, answers, and cancellation.</param>
    /// <returns>This member builder for further configuration.</returns>
    public ThemisMemberMappingBuilder<TInput, TMember> PostHandling(
        Func<TInput, TMember, ThemisMappingContext, Func<ThemisMappingResult<TInput>, IServiceProvider, IReadOnlyList<DecisionAnswer>, CancellationToken, ValueTask<ThemisCommandDirective>>> postHandling)
    {
        ArgumentNullException.ThrowIfNull(postHandling);
        EnsureCanConfigure();
        if (_postHandling is not null)
            throw new ThemisMappingException("A post-handling check has already been configured.");
        _postHandling = postHandling;
        return this;
    }

    /// <summary>Saves the configured contract factory for this member under the scenario key.</summary>
    /// <returns>The named mapping builder, ready to configure another member.</returns>
    public ThemisMapperBuilder<TInput> Complete()
    {
        EnsureCanConfigure();
        if (_map is null)
            throw new ThemisMappingException("Select a mapping scenario before completing the member.");

        _builder.Complete(_member, _getValue, _map, _preHandling, _postHandling);
        _completed = true;
        return _builder;
    }

    private void EnsureCanConfigureScenario()
    {
        EnsureCanConfigure();
        if (_map is not null)
            throw new ThemisMappingException("A mapping scenario has already been selected.");
    }

    private void EnsureCanConfigure()
    {
        if (_completed)
            throw new ThemisMappingException("A completed member mapping cannot be changed.");
    }
}
