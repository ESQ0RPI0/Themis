using Themis.Verdict.Tool;

using var cancellationSource = new CancellationTokenSource();
Console.CancelKeyPress += (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    cancellationSource.Cancel();
};

var commands = new IVerdictCommand[]
{
    new EvaluatePreflightCommand(),
    new EvaluateDecisionCommand(),
    new DiagnoseBundleCommand()
};

return await new VerdictCommandHost(commands)
    .RunAsync(args, cancellationSource.Token)
    .ConfigureAwait(false);
