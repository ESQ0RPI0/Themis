using Microsoft.Extensions.Logging;

using var cancellationSource = new CancellationTokenSource();
using var loggerFactory = LoggerFactory.Create(builder => builder.AddConsole());
ConsoleCancelEventHandler cancelHandler = (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    cancellationSource.Cancel();
};
Console.CancelKeyPress += cancelHandler;
try
{
    return await ModelTools.RunAsync(args, loggerFactory, cancellationSource.Token).ConfigureAwait(false);
}
finally
{
    Console.CancelKeyPress -= cancelHandler;
}
