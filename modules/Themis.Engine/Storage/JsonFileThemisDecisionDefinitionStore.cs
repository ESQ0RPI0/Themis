using Themis.Common.Interfaces;
using Themis.Engine.Mapping;
using Themis.Common.Exceptions;

namespace Themis.Engine.Storage;

/// <summary>Persists decision definitions as one indented JSON array.</summary>
public sealed class JsonFileThemisDecisionDefinitionStore : IThemisDecisionDefinitionStore
{
    private readonly string _filePath;
    private readonly IJsonWrapper _jsonWrapper;
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>Creates a JSON-file decision-definition store.</summary>
    /// <param name="filePath">Path to the JSON file.</param>
    /// <param name="jsonWrapper">Serializer used to read and write definitions.</param>
    public JsonFileThemisDecisionDefinitionStore(string filePath, IJsonWrapper jsonWrapper)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        _filePath = Path.GetFullPath(filePath);
        _jsonWrapper = jsonWrapper ?? throw new ArgumentNullException(nameof(jsonWrapper));
    }

    /// <inheritdoc />
    public async ValueTask<IReadOnlyList<ThemisDecisionDefinition>> GetAsync(
        string inputType,
        string mappingKey,
        CancellationToken cancellationToken = default)
    {
        ValidateScope(inputType, mappingKey);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return (await ReadAllAsync(cancellationToken).ConfigureAwait(false))
                .Where(definition =>
                    string.Equals(definition.InputType, inputType, StringComparison.Ordinal) &&
                    string.Equals(definition.MappingKey, mappingKey, StringComparison.Ordinal))
                .OrderBy(static definition => definition.DecisionKey, StringComparer.Ordinal)
                .ToArray();
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc />
    public async ValueTask AddAsync(
        ThemisDecisionDefinition definition,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(definition);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var definitions = await ReadAllAsync(cancellationToken).ConfigureAwait(false);
            if (definitions.Any(existing => HasSameIdentity(existing, definition)))
                throw new ThemisMappingException(
                    $"Decision '{definition.DecisionKey}' already exists in mapping '{definition.MappingKey}'.");

            definitions.Add(definition);
            await WriteAllAsync(definitions, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc />
    public async ValueTask UpdateAsync(
        ThemisDecisionDefinition definition,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(definition);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var definitions = await ReadAllAsync(cancellationToken).ConfigureAwait(false);
            var index = definitions.FindIndex(existing => HasSameIdentity(existing, definition));
            if (index < 0)
                throw new KeyNotFoundException(
                    $"Decision '{definition.DecisionKey}' does not exist in mapping '{definition.MappingKey}'.");

            definitions[index] = definition;
            await WriteAllAsync(definitions, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc />
    public async ValueTask<bool> DeleteAsync(
        string inputType,
        string mappingKey,
        string decisionKey,
        CancellationToken cancellationToken = default)
    {
        ValidateScope(inputType, mappingKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(decisionKey);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var definitions = await ReadAllAsync(cancellationToken).ConfigureAwait(false);
            var index = definitions.FindIndex(definition =>
                string.Equals(definition.InputType, inputType, StringComparison.Ordinal) &&
                string.Equals(definition.MappingKey, mappingKey, StringComparison.Ordinal) &&
                string.Equals(definition.DecisionKey, decisionKey, StringComparison.Ordinal));
            if (index < 0)
                return false;

            definitions.RemoveAt(index);
            await WriteAllAsync(definitions, cancellationToken).ConfigureAwait(false);
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async ValueTask<List<ThemisDecisionDefinition>> ReadAllAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_filePath))
            return [];

        var json = await File.ReadAllTextAsync(_filePath, cancellationToken).ConfigureAwait(false);
        var definitions = _jsonWrapper.Deserialize<ThemisDecisionDefinition[]>(json);
        if (definitions.Any(static definition => definition is null))
            throw new InvalidDataException($"Decision definition file '{_filePath}' contains a null entry.");
        return definitions.ToList();
    }

    private async ValueTask WriteAllAsync(
        IReadOnlyList<ThemisDecisionDefinition> definitions,
        CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(_filePath)
            ?? throw new ThemisConfigurationException($"Decision definition path '{_filePath}' has no directory.");
        Directory.CreateDirectory(directory);

        var temporaryPath = $"{_filePath}.{Guid.NewGuid():N}.tmp";
        try
        {
            await File.WriteAllTextAsync(
                temporaryPath,
                _jsonWrapper.Serialize(definitions),
                cancellationToken).ConfigureAwait(false);
            File.Move(temporaryPath, _filePath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }

    private static void ValidateScope(string inputType, string mappingKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(inputType);
        ArgumentException.ThrowIfNullOrWhiteSpace(mappingKey);
    }

    private static bool HasSameIdentity(
        ThemisDecisionDefinition left,
        ThemisDecisionDefinition right) =>
        string.Equals(left.InputType, right.InputType, StringComparison.Ordinal) &&
        string.Equals(left.MappingKey, right.MappingKey, StringComparison.Ordinal) &&
        string.Equals(left.DecisionKey, right.DecisionKey, StringComparison.Ordinal);
}
