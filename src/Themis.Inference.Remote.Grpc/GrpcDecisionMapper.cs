using System.Text.Json;
using Themis.Common;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Inference.Remote.Grpc.V1;
using V1 = Themis.Inference.Remote.Grpc.V1;
using ProtoAnswer = Themis.Inference.Remote.Grpc.V1.DecisionAnswer;
using ProtoQuestion = Themis.Inference.Remote.Grpc.V1.DecisionQuestion;
using ProtoQuestionType = Themis.Inference.Remote.Grpc.V1.DecisionQuestionType;
using ThemisAnswer = Themis.Common.DecisionAnswer;
using ThemisChoiceAnswer = Themis.Common.Answers.ChoiceAnswer;
using ThemisDecisionUsage = Themis.Common.DecisionUsage;
using ThemisNoulAnswer = Themis.Common.NoulAnswer;
using ThemisQuestion = Themis.Common.QuestionDefinition;
using ThemisQuestionType = Themis.Common.QuestionType;
using ThemisScoreAnswer = Themis.Common.Answers.ScoreAnswer;

namespace Themis.Inference.Remote.Grpc;

internal static class GrpcDecisionMapper
{
    public static DecisionInferenceRequest ToGrpcRequest(DecisionRequest request, string model)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        if (request.State.ValueKind is JsonValueKind.Undefined)
            throw new ArgumentException("The decision request state must be a defined JSON value.", nameof(request));

        var grpcRequest = new DecisionInferenceRequest
        {
            Model = model,
            StateJson = request.State.GetRawText(),
            CentralQuestion = request.CentralQuestion
        };
        foreach (var (questionId, question) in request.Questions)
            grpcRequest.Questions.Add(questionId, ToGrpcQuestion(question));

        if (request.Task is not null)
            grpcRequest.Task = request.Task;
        if (request.Language is not null)
            grpcRequest.Language = request.Language;
        if (request.Extras is { } extras)
            grpcRequest.ExtrasJson = GetRawJson(extras, "request extras");

        return grpcRequest;
    }

    public static DecisionRequest ToThemisRequest(DecisionInferenceRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.Model))
            throw new InvalidDataException("The RPC request omitted the model identifier.");
        if (request.Questions is null)
            throw new InvalidDataException("The RPC request omitted the questions map.");
        if (string.IsNullOrWhiteSpace(request.CentralQuestion))
            throw new InvalidDataException("The RPC request omitted the central question.");

        var questions = new Dictionary<string, ThemisQuestion>(StringComparer.Ordinal);
        foreach (var (questionId, question) in request.Questions)
        {
            if (question is null)
                throw new InvalidDataException($"The RPC request contains a null definition for question '{questionId}'.");
            questions.Add(questionId, new ThemisQuestion(
                ToThemisQuestionType(question.Type),
                question.Instructions,
                question.HasCriteriaJson ? ParseJson(question.CriteriaJson, $"criteria for '{questionId}'") : default));
        }

        return new DecisionRequest(
            ParseJson(request.StateJson, "state"),
            request.CentralQuestion,
            questions,
            request.Model,
            request.HasTask ? request.Task : null,
            request.HasLanguage ? request.Language : null,
            request.HasExtrasJson ? ParseJson(request.ExtrasJson, "extras") : null);
    }

    public static DecisionInferenceResponse ToGrpcResponse(
        DecisionResponse response,
        DecisionRequest request)
    {
        ArgumentNullException.ThrowIfNull(response);
        ArgumentNullException.ThrowIfNull(request);
        if (response.Answers is null)
            throw new InvalidDataException("The decision provider returned a null answers map.");
        ValidateAnswerSet(response.Answers, request);
        if (string.IsNullOrWhiteSpace(response.Model))
            throw new InvalidDataException("The decision provider returned no model identifier.");
        if (response.Usage is null)
            throw new InvalidDataException("The decision provider returned null usage.");

        var grpcResponse = new DecisionInferenceResponse
        {
            Model = response.Model,
            Usage = ToGrpcUsage(response.Usage)
        };
        foreach (var (questionId, answer) in response.Answers)
            grpcResponse.Answers.Add(questionId, ToGrpcAnswer(answer));
        if (response.Routing is not null)
            grpcResponse.Routing = ToGrpcRouting(response.Routing);

        return grpcResponse;
    }

    public static DecisionResponse ToThemisResponse(
        DecisionInferenceResponse response,
        DecisionRequest request)
    {
        ArgumentNullException.ThrowIfNull(response);
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(response.Model))
            throw new InvalidDataException("The RPC response omitted the model identifier.");
        if (response.Answers is null)
            throw new InvalidDataException("The RPC response omitted the answers map.");
        if (response.Usage is null)
            throw new InvalidDataException("The RPC response omitted usage.");

        var answers = new Dictionary<string, ThemisAnswer>(StringComparer.Ordinal);
        foreach (var (questionId, answer) in response.Answers)
            answers.Add(questionId, ToThemisAnswer(answer, questionId));
        ValidateAnswerSet(answers, request);

        return new DecisionResponse(
            answers,
            response.Model,
            ToThemisUsage(response.Usage),
            response.Routing is null ? null : ToThemisRouting(response.Routing));
    }

    private static ProtoQuestion ToGrpcQuestion(ThemisQuestion question)
    {
        ArgumentNullException.ThrowIfNull(question);
        var grpcQuestion = new ProtoQuestion
        {
            Type = ToGrpcQuestionType(question.Type),
            Instructions = question.Instructions
        };
        if (question.Criteria.ValueKind is not JsonValueKind.Undefined)
            grpcQuestion.CriteriaJson = GetRawJson(question.Criteria, "question criteria");
        return grpcQuestion;
    }

    private static ThemisQuestionType ToThemisQuestionType(ProtoQuestionType type) =>
        type switch
        {
            ProtoQuestionType.Choice => ThemisQuestionType.Choice,
            ProtoQuestionType.Score => ThemisQuestionType.Score,
            ProtoQuestionType.Noul => ThemisQuestionType.Noul,
            _ => throw new InvalidDataException($"The RPC request contains unsupported question type '{type}'.")
        };

    private static ProtoQuestionType ToGrpcQuestionType(ThemisQuestionType type) =>
        type switch
        {
            ThemisQuestionType.Choice => ProtoQuestionType.Choice,
            ThemisQuestionType.Score => ProtoQuestionType.Score,
            ThemisQuestionType.Noul => ProtoQuestionType.Noul,
            _ => throw new InvalidDataException($"Question type '{type}' is not supported by the gRPC contract.")
        };

    private static ProtoAnswer ToGrpcAnswer(ThemisAnswer answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        var grpcAnswer = new ProtoAnswer();
        switch (answer)
        {
            case ThemisNoulAnswer noul:
                grpcAnswer.Noul = new V1.NoulAnswer
                {
                    Noul = noul.Noul,
                    Probability = noul.Probability,
                    Confidence = noul.Confidence
                };
                break;
            case ThemisChoiceAnswer choice:
                grpcAnswer.Choice = new V1.ChoiceAnswer
                {
                    Choice = choice.Choice,
                    Confidence = choice.Confidence
                };
                grpcAnswer.Choice.Probabilities.Add(
                    choice.Probabilities.ToDictionary(static item => item.Key, static item => item.Value, StringComparer.Ordinal));
                break;
            case ThemisScoreAnswer score:
                grpcAnswer.Score = new V1.ScoreAnswer
                {
                    Score = score.Score,
                    ExpectedScore = score.ExpectedScore,
                    Confidence = score.Confidence
                };
                grpcAnswer.Score.Probabilities.Add(
                    score.Probabilities.ToDictionary(static item => item.Key, static item => item.Value, StringComparer.Ordinal));
                grpcAnswer.Score.Legend.Add(score.Legend);
                break;
            default:
                throw new InvalidDataException($"Decision answer type '{answer.GetType().Name}' is not supported by the gRPC contract.");
        }

        if (answer.Extras is { } extras)
            grpcAnswer.ExtrasJson = GetRawJson(extras, "answer extras");
        return grpcAnswer;
    }

    private static ThemisAnswer ToThemisAnswer(ProtoAnswer answer, string questionId)
    {
        if (answer is null)
            throw new InvalidDataException($"The RPC response contains a null answer for question '{questionId}'.");
        ThemisAnswer themisAnswer = answer.AnswerCase switch
        {
            ProtoAnswer.AnswerOneofCase.Noul => new ThemisNoulAnswer(
                answer.Noul.Noul,
                answer.Noul.Probability,
                answer.Noul.Confidence),
            ProtoAnswer.AnswerOneofCase.Choice => new ThemisChoiceAnswer(
                answer.Choice.Choice,
                answer.Choice.Probabilities.ToDictionary(StringComparer.Ordinal),
                answer.Choice.Confidence),
            ProtoAnswer.AnswerOneofCase.Score => new ThemisScoreAnswer(
                answer.Score.Score,
                answer.Score.ExpectedScore,
                answer.Score.Probabilities.ToDictionary(StringComparer.Ordinal),
                answer.Score.Legend.ToArray(),
                answer.Score.Confidence),
            _ => throw new InvalidDataException($"The RPC response omitted the answer for question '{questionId}'.")
        };

        if (answer.HasExtrasJson)
            themisAnswer = themisAnswer with { Extras = ParseJson(answer.ExtrasJson, $"answer extras for '{questionId}'") };
        return themisAnswer;
    }

    private static V1.DecisionUsage ToGrpcUsage(ThemisDecisionUsage usage)
    {
        var grpcUsage = new V1.DecisionUsage
        {
            InputTokens = usage.InputTokens,
            Questions = usage.Questions,
            LatencyMilliseconds = usage.LatencyMilliseconds
        };
        if (usage.OutputTokens is { } outputTokens)
            grpcUsage.OutputTokens = outputTokens;
        return grpcUsage;
    }

    private static ThemisDecisionUsage ToThemisUsage(V1.DecisionUsage usage) =>
        new(
            usage.InputTokens,
            usage.Questions,
            usage.LatencyMilliseconds,
            usage.HasOutputTokens ? usage.OutputTokens : null);

    private static V1.ThemisRoutingMetadata ToGrpcRouting(RoutingMetadata routing)
    {
        var grpcRouting = new V1.ThemisRoutingMetadata
        {
            Model = routing.Model,
            Reason = routing.Reason
        };
        if (routing.Language is not null)
            grpcRouting.Language = routing.Language;
        if (routing.Script is not null)
            grpcRouting.Script = routing.Script;
        if (routing.Repository is not null)
            grpcRouting.Repository = routing.Repository;
        if (routing.Workflow is not null)
            grpcRouting.Workflow = routing.Workflow;
        if (routing.ProviderKey is not null)
            grpcRouting.ProviderKey = routing.ProviderKey;
        return grpcRouting;
    }

    private static RoutingMetadata ToThemisRouting(V1.ThemisRoutingMetadata routing) =>
        new(
            routing.Model,
            routing.Reason,
            routing.HasLanguage ? routing.Language : null,
            routing.HasScript ? routing.Script : null,
            routing.HasRepository ? routing.Repository : null,
            routing.HasWorkflow ? routing.Workflow : null,
            routing.HasProviderKey ? routing.ProviderKey : null);

    private static void ValidateAnswerSet(
        IReadOnlyDictionary<string, ThemisAnswer> answers,
        DecisionRequest request)
    {
        if (answers.Count != request.Questions.Count)
            throw new InvalidDataException(
                $"The RPC response returned {answers.Count} answers for {request.Questions.Count} questions.");

        foreach (var (questionId, question) in request.Questions)
        {
            if (!answers.TryGetValue(questionId, out var answer))
                throw new InvalidDataException($"The RPC response omitted answer '{questionId}'.");
            if (answer is null)
                throw new InvalidDataException($"The RPC response contains a null answer for question '{questionId}'.");

            var matches = (question.Type, answer) switch
            {
                (ThemisQuestionType.Choice, ThemisChoiceAnswer) => true,
                (ThemisQuestionType.Score, ThemisScoreAnswer) => true,
                (ThemisQuestionType.Noul, ThemisNoulAnswer) => true,
                _ => false
            };
            if (!matches)
                throw new InvalidDataException(
                    $"The RPC response returned answer type '{answer.GetType().Name}' for question '{questionId}' of type '{question.Type}'.");
        }
    }

    private static JsonElement ParseJson(string json, string context)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.Clone();
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"The RPC {context} field contains invalid JSON.", exception);
        }
    }

    private static string GetRawJson(JsonElement value, string context)
    {
        if (value.ValueKind is JsonValueKind.Undefined)
            throw new InvalidDataException($"The {context} field is not a defined JSON value.");
        return value.GetRawText();
    }
}
