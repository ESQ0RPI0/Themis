using System.Reflection;
using System.Text.Json;

namespace Rldc.Common.Attributes;

/// <summary>Discovers annotated decision contracts and validates their metadata.</summary>
public sealed class AnnotatedDecisionContractInspector
{
    /// <summary>Inspects a contract type.</summary>
    /// <typeparam name="TContract">Contract type to inspect.</typeparam>
    /// <returns>The discovered contract descriptor.</returns>
    public AnnotatedDecisionContract Inspect<TContract>() =>
        Inspect(typeof(TContract));

    /// <summary>Inspects a contract type.</summary>
    /// <param name="contractType">Contract type to inspect.</param>
    /// <returns>The discovered contract descriptor.</returns>
    public AnnotatedDecisionContract Inspect(Type contractType)
    {
        ArgumentNullException.ThrowIfNull(contractType);
        if (!contractType.IsClass && !contractType.IsValueType)
            throw new ArgumentException("Decision contracts must be classes, records, or structs.", nameof(contractType));

        var contractAttribute = contractType.GetCustomAttributes<DecisionContractAttribute>(true).SingleOrDefault()
            ?? throw new ArgumentException(
                $"Type '{contractType.FullName}' must have a DecisionContractAttribute.",
                nameof(contractType));
        var questionAttributes = contractType.GetCustomAttributes<DecisionQuestionAttribute>(true).ToArray();
        var centralQuestion = ResolveCentralQuestion(contractAttribute, questionAttributes, contractType);
        var typeAttribute = contractType.GetCustomAttributes<DecisionAttribute>(true).SingleOrDefault();
        var members = contractType
            .GetMembers(BindingFlags.Instance | BindingFlags.Public)
            .Where(member => member.MemberType is MemberTypes.Property or MemberTypes.Field)
            .Select(member => (Member: member, Attribute: member.GetCustomAttributes<DecisionAttribute>(true).SingleOrDefault()))
            .Where(item => item.Attribute is not null)
            .ToArray();

        if (typeAttribute is null && members.Length == 0)
            throw new ArgumentException(
                $"Type '{contractType.FullName}' must have a decision attribute on the type or a public member.",
                nameof(contractType));

        var questions = members.Length > 0
            ? members.Select(item => CreateQuestion(item.Member, item.Attribute!)).ToArray()
            : [CreateQuestion(null, typeAttribute!, contractType)];

        var duplicate = questions.GroupBy(question => question.Name, StringComparer.Ordinal)
            .FirstOrDefault(group => group.Count() > 1);
        if (duplicate is not null)
            throw new ArgumentException($"Question name '{duplicate.Key}' is declared more than once.", nameof(contractType));

        return new AnnotatedDecisionContract(contractType, centralQuestion, questions);
    }

    private static string ResolveCentralQuestion(
        DecisionContractAttribute contractAttribute,
        IReadOnlyList<DecisionQuestionAttribute> questionAttributes,
        Type contractType)
    {
        var propertyQuestion = string.IsNullOrWhiteSpace(contractAttribute.Question)
            ? null
            : contractAttribute.Question.Trim();
        if (questionAttributes.Count > 1)
            throw new ArgumentException(
                $"Type '{contractType.FullName}' declares more than one DecisionQuestionAttribute.",
                nameof(contractType));
        var attributeQuestion = questionAttributes.SingleOrDefault()?.Question;
        if (propertyQuestion is not null && attributeQuestion is not null)
            throw new ArgumentException(
                $"Type '{contractType.FullName}' must declare the central question either on DecisionContractAttribute.Question or DecisionQuestionAttribute, not both.",
                nameof(contractType));
        return propertyQuestion ?? attributeQuestion
            ?? throw new ArgumentException(
                $"Type '{contractType.FullName}' must declare a central decision question.",
                nameof(contractType));
    }

    private static AnnotatedQuestion CreateQuestion(
        MemberInfo? member,
        DecisionAttribute attribute,
        Type? contractType = null)
    {
        var name = attribute.Name ?? member?.Name ?? contractType?.Name
            ?? throw new InvalidOperationException("A question must have a name.");
        var valueType = member switch
        {
            PropertyInfo property => property.PropertyType,
            FieldInfo field => field.FieldType,
            _ => typeof(object)
        };
        var criteria = ParseCriteria(attribute);
        return new AnnotatedQuestion(name, GetQuestionType(attribute), attribute.Instructions, criteria, member, valueType);
    }

    private static QuestionType GetQuestionType(DecisionAttribute attribute) =>
        attribute switch
        {
            ChoiceAttribute => QuestionType.Choice,
            ScoreAttribute => QuestionType.Score,
            NoulAttribute => QuestionType.Noul,
            _ => throw new ArgumentException($"Unsupported decision attribute '{attribute.GetType().FullName}'.")
        };

    private static JsonElement ParseCriteria(DecisionAttribute attribute)
    {
        if (!string.IsNullOrWhiteSpace(attribute.CriteriaJson))
            return JsonSerializer.Deserialize<JsonElement>(attribute.CriteriaJson);

        return attribute switch
        {
            ChoiceAttribute choice when choice.Options.Length > 0 =>
                JsonSerializer.SerializeToElement(choice.Options),
            ScoreAttribute score when score.Legend.Length > 0 =>
                JsonSerializer.SerializeToElement(score.Legend),
            _ => default
        };
    }
}
