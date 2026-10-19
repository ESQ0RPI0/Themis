using Themis.Common;
using Themis.Core;
using Themis.Engine.Interfaces;
using Themis.Engine.Mapping;
using Themis.Common.Exceptions;

namespace Themis.Engine;

/// <summary>Executes queued input sequences through mapping profiles and Themis inference.</summary>
/// <param name="router">Decision router used for model inference.</param>
/// <param name="commandQueue">FIFO source of input commands.</param>
/// <param name="mapper">Mappings for the input type.</param>
/// <param name="commandService">Service that evaluates mapping checks.</param>
/// <param name="serviceProvider">Provider for the active processing scope.</param>
internal sealed class ThemisProcessor<TInput>(
    ThemisDecisionRouter router,
    IThemisCommandQueue<TInput> commandQueue,
    IThemisMapper<TInput> mapper,
    IThemisCommandService<TInput> commandService,
    IServiceProvider serviceProvider) : IThemisProcessor<TInput>
{
    private readonly ThemisDecisionRouter _router = router ?? throw new ArgumentNullException(nameof(router));
    private readonly IThemisCommandQueue<TInput> _commandQueue =
        commandQueue ?? throw new ArgumentNullException(nameof(commandQueue));
    private readonly IThemisMapper<TInput> _mapper = mapper ?? throw new ArgumentNullException(nameof(mapper));
    private readonly IThemisCommandService<TInput> _commandService =
        commandService ?? throw new ArgumentNullException(nameof(commandService));
    private readonly IServiceProvider _serviceProvider =
        serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));

    /// <inheritdoc />
    public async Task<IEnumerable<DecisionAnswer>> ProcessAsync(CancellationToken cancellationToken = default)
    {
        var result = await ProcessDetailedAsync(cancellationToken).ConfigureAwait(false);
        return result.Answers;
    }

    /// <inheritdoc />
    public async Task<ThemisHandlerResult<TInput>> ProcessDetailedAsync(CancellationToken cancellationToken = default)
    {
        var mappedResults = new List<ThemisMappingResult<TInput>>();
        var answerHistory = new List<DecisionAnswer>();

        while (_commandQueue.TryDequeue(out var command))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (command is null)
                continue;
            if (command.IsBreakRequested)
                continue;

            using var enumerator = command.Inputs.GetEnumerator();
            while (!command.IsBreakRequested)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!enumerator.MoveNext())
                    break;
                var input = enumerator.Current;
                ArgumentNullException.ThrowIfNull(input);
                var shouldBreak = false;
                await foreach (var decision in _mapper.MapOneAsync(
                                   input,
                                   _serviceProvider,
                                   command.Key,
                                   answerHistory,
                                   cancellationToken).ConfigureAwait(false))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!await _commandService.CanHandleAsync(
                            decision,
                            _serviceProvider,
                            answerHistory,
                            cancellationToken).ConfigureAwait(false))
                    {
                        continue;
                    }

                    var repetitionCount = _commandService.GetRepetitionCount(decision);
                    var historyStart = answerHistory.Count;
                    var answers = new List<DecisionAnswer>(repetitionCount);
                    ThemisMappingResult<TInput>? finalResult = null;
                    for (var index = 0; index < repetitionCount; index++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var request = _commandService.PrepareRequest(decision, input, answerHistory);
                        var response = await _router.PredictAsync(request, cancellationToken).ConfigureAwait(false);
                        var answer = decision.Contract.AnswerSelector(response)
                            ?? throw new ThemisMappingException("A mapping answer selector returned null.");
                        answers.Add(answer);
                        answerHistory.Add(answer);
                        finalResult = new ThemisMappingResult<TInput>(
                            input,
                            decision.Member,
                            response,
                            answer,
                            decision.Contract.PreHandling,
                            decision.Contract.PostHandling);
                        var directive = await _commandService.AfterHandleAsync(
                            decision,
                            finalResult,
                            _serviceProvider,
                            answerHistory,
                            cancellationToken).ConfigureAwait(false);
                        if (directive == ThemisCommandDirective.BreakCurrentSequence)
                        {
                            command.BreakCurrentSequence();
                            shouldBreak = true;
                            break;
                        }
                    }

                    if (finalResult is null)
                        continue;

                    var aggregate = _commandService.AggregateAnswers(decision, answers);
                    if (repetitionCount > 1)
                    {
                        answerHistory.RemoveRange(historyStart, answers.Count);
                        answerHistory.Add(aggregate);
                    }

                    mappedResults.Add(finalResult with { Answer = aggregate });

                    if (shouldBreak)
                        break;
                }

                if (shouldBreak)
                    break;
            }
        }

        return new ThemisHandlerResult<TInput>(mappedResults);
    }
}
