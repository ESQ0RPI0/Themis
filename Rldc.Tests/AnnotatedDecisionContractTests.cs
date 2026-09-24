using System.Text.Json;
using Rldc.Common;
using Rldc.Common.Answers;
using Rldc.Common.Attributes;
using Rldc.Common.Responses;

namespace Rldc.Tests;

[TestClass]
public sealed class AnnotatedDecisionContractTests
{
    [TestMethod]
    public void Inspect_WhenMembersAreAnnotated_CreatesTypedQuestions()
    {
        var inspector = new AnnotatedDecisionContractInspector();

        var contract = inspector.Inspect<CustomerDecision>();

        Assert.HasCount(2, contract.Questions);
        Assert.AreEqual(QuestionType.Choice, contract.Questions[0].Type);
        Assert.AreEqual(QuestionType.Score, contract.Questions[1].Type);
    }

    [TestMethod]
    public void Inspect_WhenClassPropertiesAndFieldsAreAnnotated_CreatesQuestions()
    {
        var contract = new AnnotatedDecisionContractInspector().Inspect<TicketDecision>();

        Assert.HasCount(2, contract.Questions);
        Assert.IsNotNull(contract.Questions.SingleOrDefault(question => question.Name == "queue"));
        Assert.IsNotNull(contract.Questions.SingleOrDefault(question => question.Name == "urgent"));
    }

    [TestMethod]
    public void CreateRequest_WhenTypeIsAnnotated_UsesOneQuestionForWholeState()
    {
        var contract = new AnnotatedDecisionContractInspector().Inspect<ClassificationState>();

        var request = contract.CreateRequest(new ClassificationState { Text = "known ticket" });

        Assert.HasCount(1, request.Questions);
        Assert.AreEqual(QuestionType.Choice, request.Questions["classification"].Type);
        Assert.AreEqual(JsonValueKind.Array, request.Questions["classification"].Criteria.ValueKind);
    }

    [TestMethod]
    public void Materialize_WhenWritableFieldIsAnnotated_AssignsAnswer()
    {
        var contract = new AnnotatedDecisionContractInspector().Inspect<FieldDecision>();
        var response = new DecisionResponse(
            new Dictionary<string, DecisionAnswer>
            {
                ["Result"] = new ChoiceAnswer("accepted", new Dictionary<string, double>(), 1)
            },
            "test",
            new DecisionUsage(0, 1));

        var result = contract.Materialize<FieldDecision>(response);

        Assert.AreEqual("accepted", result.Result);
    }

    [TestMethod]
    public void Materialize_WhenStructUsesEnumAndNullableValues_ConvertsAnswers()
    {
        var contract = new AnnotatedDecisionContractInspector().Inspect<StructDecision>();
        var response = new DecisionResponse(
            new Dictionary<string, DecisionAnswer>
            {
                ["Status"] = new ChoiceAnswer("Approved", new Dictionary<string, double>(), 1),
                ["Confidence"] = new ScoreAnswer(2, 2, new Dictionary<string, double>(), ["low", "medium", "high"], 1)
            },
            "test",
            new DecisionUsage(0, 2));

        var result = contract.Materialize<StructDecision>(response);

        Assert.AreEqual(DecisionStatus.Approved, result.Status);
        Assert.AreEqual(2, result.Confidence);
    }

    [TestMethod]
    public void Materialize_WhenAnswerIsMissing_ThrowsInvalidOperationException()
    {
        var contract = new AnnotatedDecisionContractInspector().Inspect<CustomerDecision>();
        var response = new DecisionResponse(
            new Dictionary<string, DecisionAnswer>(),
            "test",
            new DecisionUsage(0, 0));

        Assert.ThrowsExactly<InvalidOperationException>(
            () => contract.Materialize<CustomerDecision>(response));
    }

    [TestMethod]
    public void CreateRequest_WhenContractIsAnnotated_UsesSerializedStateAndMetadata()
    {
        var contract = new AnnotatedDecisionContractInspector().Inspect<CustomerDecision>();
        var state = new CustomerDecision("billing", 3);

        var request = contract.CreateRequest(state);

        Assert.AreEqual(JsonValueKind.Object, request.State.ValueKind);
        Assert.AreEqual("What type of customer is this?", request.CentralQuestion);
        Assert.AreEqual("Select a department.", request.Questions["Department"].Instructions);
        Assert.AreEqual(QuestionType.Score, request.Questions["Urgency"].Type);
    }

    [TestMethod]
    public void Materialize_WhenResponseMatchesRecordContract_CreatesRecord()
    {
        var contract = new AnnotatedDecisionContractInspector().Inspect<CustomerDecision>();
        var response = new DecisionResponse(
            new Dictionary<string, DecisionAnswer>
            {
                ["Department"] = new ChoiceAnswer("support", new Dictionary<string, double>(), 1),
                ["Urgency"] = new ScoreAnswer(2, 2, new Dictionary<string, double>(), ["low", "medium", "high"], 1)
            },
            "test",
            new DecisionUsage(0, 2));

        var result = contract.Materialize<CustomerDecision>(response);

        Assert.AreEqual("support", result.Department);
        Assert.AreEqual(2, result.Urgency);
    }

    [TestMethod]
    public void Inspect_WhenContractHasNoAttributes_ThrowsArgumentException()
    {
        Assert.ThrowsExactly<ArgumentException>(
            () => new AnnotatedDecisionContractInspector().Inspect<UnannotatedContract>());
    }

    [TestMethod]
    public void Inspect_WhenCentralQuestionIsMissing_ThrowsArgumentException()
    {
        Assert.ThrowsExactly<ArgumentException>(
            () => new AnnotatedDecisionContractInspector().Inspect<MissingQuestionContract>());
    }

    [TestMethod]
    public void Inspect_WhenBothCentralQuestionFormsAreDeclared_ThrowsArgumentException()
    {
        Assert.ThrowsExactly<ArgumentException>(
            () => new AnnotatedDecisionContractInspector().Inspect<ConflictingQuestionContract>());
    }

    [DecisionContract(Name = "customer", Question = "What type of customer is this?")]
    private sealed record CustomerDecision(
        [property: Choice("Select a department.", "billing", "support")]
        string Department,
        [property: Score("Rate urgency.", "low", "medium", "high")]
        double Urgency);

    private sealed class UnannotatedContract
    {
        public string Value { get; set; } = string.Empty;
    }

    [DecisionContract(Name = "missing")]
    private sealed class MissingQuestionContract
    {
        [Choice("Choose a value.", "a", "b")]
        public string Value { get; set; } = string.Empty;
    }

    [DecisionContract(Name = "conflicting", Question = "Which value applies?")]
    [DecisionQuestion("What other value applies?")]
    private sealed class ConflictingQuestionContract
    {
        [Choice("Choose a value.", "a", "b")]
        public string Value { get; set; } = string.Empty;
    }

    [DecisionContract(Name = "ticket", Question = "How should this ticket be handled?")]
    private sealed class TicketDecision
    {
        [Choice("Select the queue.", "billing", "support", Name = "queue")]
        public string Queue { get; set; } = string.Empty;

        [Noul("Is the ticket urgent?", Name = "urgent")]
        public bool Urgent = false;
    }

    [DecisionContract(Name = "classification")]
    [DecisionQuestion("What classification applies to this state?")]
    [Choice("Select the classification.", Name = "classification", CriteriaJson = """["new","known"]""")]
    private sealed class ClassificationState
    {
        public string Text { get; set; } = string.Empty;
    }

    [DecisionContract(Name = "field", Question = "What is the field decision?")]
    private sealed class FieldDecision
    {
        [Choice("Choose a result.", "accepted", "rejected")]
        public string Result = string.Empty;
    }

    private enum DecisionStatus
    {
        Pending,
        Approved
    }

    [DecisionContract(Name = "struct", Question = "What is the structured decision?")]
    private struct StructDecision
    {
        [Choice("Select the status.", "Pending", "Approved")]
        public DecisionStatus Status { get; set; }

        [Score("Rate confidence.", "low", "medium", "high")]
        public int? Confidence { get; set; }
    }
}
