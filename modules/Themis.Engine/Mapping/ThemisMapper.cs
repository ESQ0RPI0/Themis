using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Themis.Common;
using Themis.Common.Attributes;
using Themis.Common.Interfaces;
using Themis.Common.Requests;
using Themis.Engine.Interfaces;

namespace Themis.Engine.Mapping;

/// <summary>Executes registered mappings for a specific input type.</summary>
/// <typeparam name="TInput">Input model type.</typeparam>
/// <param name="registry">Store containing input-type mapping profiles.</param>
/// <param name="inspector">Inspector used to apply mapping attributes.</param>
/// <param name="options">Settings controlling stored decision execution.</param>
/// <param name="jsonWrapper">Serializer used to build request context.</param>
internal sealed class ThemisMapper<TInput>(
    ThemisMappingRegistry registry,
    MappingAttributeInspector inspector,
    ThemisEngineOptions options,
    IJsonWrapper jsonWrapper) : IThemisMapper<TInput>
{
    private readonly ThemisMappingRegistry _registry = registry ?? throw new ArgumentNullException(nameof(registry));
    private readonly MappingAttributeInspector _inspector = inspector ?? throw new ArgumentNullException(nameof(inspector));
    private readonly ThemisEngineOptions _options = options ?? throw new ArgumentNullException(nameof(options));
    private readonly IJsonWrapper _jsonWrapper = jsonWrapper ?? throw new ArgumentNullException(nameof(jsonWrapper));

    /// <inheritdoc />
    public ThemisMapperBuilder<TInput> CreateMap(string key) =>
        new(_registry, key, _inspector);

    /// <inheritdoc />
    public IEnumerable<ThemisMappedDecision<TInput>> MapOne(
        TInput input,
        IServiceProvider serviceProvider,
        string? key = null,
        IReadOnlyList<DecisionAnswer>? currentResults = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(serviceProvider);
        var profile = _registry.Get<TInput>(key);

        var priorResults = currentResults ?? Array.Empty<DecisionAnswer>();
        var inputType = input.GetType();
        foreach (var mapping in profile.Mappings)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var attributes = _inspector.GetAttributes(inputType, mapping.Member);
            yield return mapping.Map(input, new ThemisMappingContext(priorResults, attributes), serviceProvider);
        }
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<ThemisMappedDecision<TInput>> MapOneAsync(
        TInput input,
        IServiceProvider serviceProvider,
        string? key = null,
        IReadOnlyList<DecisionAnswer>? currentResults = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(serviceProvider);

        var (profile, mappingKey) = _registry.GetForExecution<TInput>(
            key,
            _options.EnableStoredDecisionMappings);
        var priorResults = currentResults ?? Array.Empty<DecisionAnswer>();
        var inputType = input.GetType();
        var storedMappings = new List<(
            ThemisDecisionDefinition Definition,
            MemberInfo Member,
            IReadOnlyList<PermissiveAttribute> Attributes)>();

        if (_options.EnableStoredDecisionMappings)
        {
            var store = serviceProvider.GetService<IThemisDecisionDefinitionStore>()
                ?? throw new InvalidOperationException(
                    "Stored decision mappings are enabled, but no IThemisDecisionDefinitionStore is registered.");
            var typeName = typeof(TInput).FullName
                ?? throw new InvalidOperationException($"Input type '{typeof(TInput)}' has no full name.");
            var definitions = await store.GetAsync(typeName, mappingKey, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("The decision definition store returned a null collection.");
            if (definitions.Any(static definition => definition is null))
                throw new InvalidOperationException("The decision definition store returned a null definition.");

            var decisionKeys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var definition in definitions.OrderBy(
                         static definition => definition.DecisionKey,
                         StringComparer.Ordinal))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!decisionKeys.Add(definition.DecisionKey))
                    throw new InvalidOperationException(
                        $"Decision key '{definition.DecisionKey}' occurs more than once in mapping '{mappingKey}'.");

                if (!string.Equals(definition.InputType, typeName, StringComparison.Ordinal) ||
                    !string.Equals(definition.MappingKey, mappingKey, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException(
                        $"Decision '{definition.DecisionKey}' does not match input type '{typeName}' and mapping '{mappingKey}'.");
                }

                var member = GetMember(typeof(TInput), definition.MemberName);
                var attributes = _inspector.GetAttributes(inputType, member);
                storedMappings.Add((definition, member, attributes));
            }

            if (profile.Mappings.Count == 0 && storedMappings.Count == 0)
            {
                throw new InvalidOperationException(
                    $"No code-defined or stored decisions are registered for '{typeName}' with mapping key '{mappingKey}'.");
            }
        }

        foreach (var mapping in profile.Mappings)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var attributes = _inspector.GetAttributes(inputType, mapping.Member);
            yield return mapping.Map(input, new ThemisMappingContext(priorResults, attributes), serviceProvider);
        }

        if (!_options.EnableStoredDecisionMappings)
            yield break;

        foreach (var (definition, member, attributes) in storedMappings)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var context = new ThemisMappingContext(priorResults, attributes);
            var request = definition.ResolverKey is null
                ? CreateDefaultRequest(definition, input)
                : await ResolveRequestAsync(
                    definition,
                    input,
                    member,
                    context.CurrentResults,
                    serviceProvider,
                    cancellationToken).ConfigureAwait(false);
            if (request is null)
                throw new InvalidOperationException(
                    $"Resolver for decision '{definition.DecisionKey}' returned a null request.");
            if (request.Questions is null || !request.Questions.ContainsKey(definition.AnswerKey))
            {
                throw new InvalidOperationException(
                    $"Request resolver for decision '{definition.DecisionKey}' omitted answer key '{definition.AnswerKey}'.");
            }

            var contract = new ThemisMappingContract<TInput>(request, definition.AnswerKey)
                .BindTargetMember(member);
            yield return new ThemisMappedDecision<TInput>(contract);
        }
    }

    private async ValueTask<DecisionRequest> ResolveRequestAsync(
        ThemisDecisionDefinition definition,
        TInput input,
        MemberInfo member,
        IReadOnlyList<DecisionAnswer> currentResults,
        IServiceProvider serviceProvider,
        CancellationToken cancellationToken)
    {
        var resolvers = serviceProvider.GetServices<IThemisStoredDecisionResolver<TInput>>()
            .Where(resolver => string.Equals(
                resolver.Key,
                definition.ResolverKey,
                StringComparison.Ordinal))
            .Take(2)
            .ToArray();
        if (resolvers.Length == 0)
        {
            throw new InvalidOperationException(
                $"No stored decision resolver is registered with key '{definition.ResolverKey}'.");
        }

        if (resolvers.Length > 1)
        {
            throw new InvalidOperationException(
                $"More than one stored decision resolver is registered with key '{definition.ResolverKey}'.");
        }

        return await resolvers[0].ResolveAsync(
            definition,
            input,
            member,
            currentResults,
            serviceProvider,
            cancellationToken).ConfigureAwait(false);
    }

    private DecisionRequest CreateDefaultRequest(ThemisDecisionDefinition definition, TInput input)
    {
        using var stateDocument = JsonDocument.Parse("{}");
        using var contextDocument = JsonDocument.Parse(_jsonWrapper.Serialize(input));
        var extras = new Dictionary<string, JsonElement>(StringComparer.Ordinal)
        {
            ["context"] = contextDocument.RootElement.Clone()
        };
        using var extrasDocument = JsonDocument.Parse(_jsonWrapper.Serialize(extras));

        return new DecisionRequest(
            stateDocument.RootElement.Clone(),
            definition.CentralQuestion,
            definition.Questions,
            extras: extrasDocument.RootElement.Clone());
    }

    private static MemberInfo GetMember(Type inputType, string memberName)
    {
        var members = inputType.GetMember(
                memberName,
                BindingFlags.Instance | BindingFlags.Public)
            .Where(static member =>
                member is FieldInfo ||
                member is PropertyInfo property && property.GetIndexParameters().Length == 0)
            .ToArray();
        if (members.Length != 1)
        {
            throw new InvalidOperationException(
                $"Stored decision target '{memberName}' must identify one public property or field on '{inputType.FullName}'.");
        }

        return members[0];
    }
}
