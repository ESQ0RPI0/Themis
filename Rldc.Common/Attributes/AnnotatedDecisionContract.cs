using System.Reflection;
using System.Text.Json;
using Rldc.Common.Requests;
using Rldc.Common.Responses;

namespace Rldc.Common.Attributes;

/// <summary>Describes and executes a decision contract declared with attributes.</summary>
public sealed class AnnotatedDecisionContract
{
    private readonly IReadOnlyList<AnnotatedQuestion> _questions;

    internal AnnotatedDecisionContract(
        Type contractType,
        string centralQuestion,
        IReadOnlyList<AnnotatedQuestion> questions)
    {
        ContractType = contractType;
        CentralQuestion = centralQuestion;
        _questions = questions;
    }

    /// <summary>Gets the annotated contract type.</summary>
    public Type ContractType { get; }

    /// <summary>Gets the central question evaluated against the contract state.</summary>
    public string CentralQuestion { get; }

    /// <summary>Gets the questions declared by the contract.</summary>
    public IReadOnlyList<AnnotatedQuestion> Questions => _questions;

    /// <summary>Creates a decision request using the object as model state.</summary>
    /// <param name="state">State object supplied to the model.</param>
    /// <param name="model">Optional model identifier.</param>
    /// <param name="task">Optional task identifier.</param>
    /// <param name="language">Optional language hint.</param>
    /// <returns>A request using the annotated questions.</returns>
    public DecisionRequest CreateRequest(object state, string? model = null, string? task = null, string? language = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state.GetType() != ContractType)
            throw new ArgumentException($"Expected state of type '{ContractType.FullName}'.", nameof(state));

        var questions = _questions.ToDictionary(
            question => question.Name,
            question => new QuestionDefinition(question.Type, question.Instructions, question.Criteria),
            StringComparer.Ordinal);
        return new DecisionRequest(JsonSerializer.SerializeToElement(state), CentralQuestion, questions, model, task, language);
    }

    /// <summary>Creates a contract object from a decision response.</summary>
    /// <typeparam name="TContract">Contract type to create.</typeparam>
    /// <param name="response">Decision response to materialize.</param>
    /// <returns>A populated contract instance.</returns>
    public TContract Materialize<TContract>(DecisionResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);
        if (typeof(TContract) != ContractType)
            throw new ArgumentException($"Expected result type '{ContractType.FullName}'.", nameof(TContract));

        var values = _questions.ToDictionary(
            question => question.Member?.Name ?? question.Name,
            question => question.ReadAnswer(response),
            StringComparer.Ordinal);

        if (ContractType.IsValueType)
        {
            var value = Activator.CreateInstance(ContractType)
                ?? throw new InvalidOperationException($"Could not create '{ContractType.FullName}'.");
            foreach (var question in _questions)
                question.Assign(value, values[question.Member?.Name ?? question.Name]);
            return (TContract)value;
        }

        var constructor = ContractType.GetConstructor(Type.EmptyTypes);
        if (constructor is not null)
        {
            var instance = constructor.Invoke(null);
            foreach (var question in _questions)
                question.Assign(instance, values[question.Member?.Name ?? question.Name]);
            return (TContract)instance;
        }

        var primaryConstructor = ContractType.GetConstructors()
            .OrderByDescending(candidate => candidate.GetParameters().Length)
            .FirstOrDefault()
            ?? throw new InvalidOperationException($"Type '{ContractType.FullName}' has no usable constructor.");
        var arguments = primaryConstructor.GetParameters()
            .Select(parameter =>
            {
                var question = _questions.FirstOrDefault(candidate =>
                    string.Equals(candidate.Member?.Name, parameter.Name, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(candidate.Name, parameter.Name, StringComparison.OrdinalIgnoreCase));
                return question is null
                    ? parameter.HasDefaultValue ? parameter.DefaultValue : GetDefault(parameter.ParameterType)
                    : values[question.Member?.Name ?? question.Name];
            })
            .ToArray();
        return (TContract)primaryConstructor.Invoke(arguments);
    }

    private static object? GetDefault(Type type) =>
        type.IsValueType ? Activator.CreateInstance(type) : null;
}

/// <summary>Describes one annotated question and its target member.</summary>
public sealed class AnnotatedQuestion
{
    private readonly MemberInfo? _member;

    internal AnnotatedQuestion(
        string name,
        QuestionType type,
        string instructions,
        JsonElement criteria,
        MemberInfo? member,
        Type valueType)
    {
        Name = name;
        Type = type;
        Instructions = instructions;
        Criteria = criteria;
        _member = member;
        ValueType = valueType;
    }

    /// <summary>Gets the question identifier.</summary>
    public string Name { get; }

    /// <summary>Gets the question type.</summary>
    public QuestionType Type { get; }

    /// <summary>Gets the provider instructions.</summary>
    public string Instructions { get; }

    /// <summary>Gets the question criteria.</summary>
    public JsonElement Criteria { get; }

    /// <summary>Gets the target value type.</summary>
    public Type ValueType { get; }

    /// <summary>Gets the annotated member, when the question targets one.</summary>
    public MemberInfo? Member => _member;

    internal object? ReadAnswer(DecisionResponse response)
    {
        if (!response.Answers.TryGetValue(Name, out var answer))
            throw new InvalidOperationException($"Response does not contain answer '{Name}'.");

        object value = answer switch
        {
            Answers.ChoiceAnswer choice => choice.Choice,
            Answers.ScoreAnswer score => score.Score,
            NoulAnswer noul => noul.Noul,
            _ => throw new InvalidOperationException($"Unsupported answer type '{answer.GetType().FullName}'.")
        };
        return ConvertValue(value, ValueType);
    }

    internal void Assign(object target, object? value)
    {
        if (_member is PropertyInfo property)
        {
            if (!property.CanWrite)
                throw new InvalidOperationException($"Property '{property.Name}' must be writable.");
            property.SetValue(target, value);
            return;
        }

        if (_member is FieldInfo field)
        {
            if (field.IsInitOnly)
                throw new InvalidOperationException($"Field '{field.Name}' must be writable.");
            field.SetValue(target, value);
            return;
        }

        throw new InvalidOperationException(
            $"Question '{Name}' has no writable member. Use a constructor parameter with the same name.");
    }

    private static object? ConvertValue(object value, Type targetType)
    {
        var nullableType = Nullable.GetUnderlyingType(targetType);
        if (nullableType is not null)
            return ConvertValue(value, nullableType);
        if (targetType.IsInstanceOfType(value))
            return value;
        if (targetType.IsEnum)
            return Enum.Parse(targetType, Convert.ToString(value)!, true);
        if (targetType == typeof(string))
            return Convert.ToString(value);
        return Convert.ChangeType(value, targetType);
    }
}
