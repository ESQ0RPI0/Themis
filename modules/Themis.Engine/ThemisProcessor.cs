using Rldc.Common;
using Rldc.Core;
using Rldc.Engine.Interfaces;
using Rldc.Engine.Mapping;

namespace Rldc.Engine;

/// <summary>Executes queued input sequences through mapping profiles and RLDC inference.</summary>
/// <param name="router">Decision router used for model inference.</param>
/// <param name="commandQueue">FIFO source of input commands.</param>
/// <param name="mapper">Mappings for the input type.</param>
/// <param name="commandService">Service that evaluates mapping checks.</param>
/// <param name="serviceProvider">Provider for the active processing scope.</param>
internal sealed class RldcProcessor<TInput>(
    RldcDecisionRouter router,
    IRldcCommandQueue<TInput> commandQueue,
    IRldcMapper<TInput> mapper,
    IRldcCommandService<TInput> commandService,
    IServiceProvider serviceProvider) : IRldcProcessor<TInput>
{
    private readonly RldcDecisionRouter _router = router ?? throw new ArgumentNullException(nameof(router));
    private readonly IRldcCommandQueue<TInput> _commandQueue =
        commandQueue ?? throw new ArgumentNullException(nameof(commandQueue));
    private readonly IRldcMapper<TInput> _mapper = mapper ?? throw new ArgumentNullException(nameof(mapper));
    private readonly IRldcCommandService<TInput> _commandService =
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
    public async Task<RldcHandlerResult<TInput>> ProcessDetailedAsync(CancellationToken cancellationToken = default)
    {
        var mappedResults = new List<RldcMappingResult<TInput>>();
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
                foreach (var decision in _mapper.MapOne(
                    input,
                    _serviceProvider,
                    command.Key,
                    answerHistory,
                    cancellationToken))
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
                    RldcMappingResult<TInput>? finalResult = null;
                    for (var index = 0; index < repetitionCount; index++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var request = _commandService.PrepareRequest(decision, input, answerHistory);
                        var response = await _router.PredictAsync(request, cancellationToken).ConfigureAwait(false);
                        var answer = decision.Contract.AnswerSelector(response)
                            ?? throw new InvalidOperationException("A mapping answer selector returned null.");
                        answers.Add(answer);
                        answerHistory.Add(answer);
                        finalResult = new RldcMappingResult<TInput>(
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
                        if (directive == RldcCommandDirective.BreakCurrentSequence)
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

        return new RldcHandlerResult<TInput>(mappedResults);
    }
}
