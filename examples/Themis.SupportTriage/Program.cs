using Microsoft.Extensions.DependencyInjection;
using Themis.Core;
using Themis.Core.Extensions;
using Themis.Core.Interfaces;
using Themis.Inference.Remote.Jev;
using Themis.SupportTriage;

var isDemoMode = args.Length > 0 && string.Equals(args[0], "--demo", StringComparison.OrdinalIgnoreCase);
var ticketArgs = isDemoMode ? args[1..] : args;

var ticket = ticketArgs.Length == 0
    ? new SupportTicket(
        "I was charged twice for one annual subscription. The second charge posted today, " +
        "the order page shows one renewal, and the duplicate is still on my statement after six hours.",
        "One customer is affected; the renewal is active and the second charge appears settled.",
        ["Customer checked the order page", "No refund request has been submitted yet."])
    : new SupportTicket(
        string.Join(' ', ticketArgs),
        "Not specified.",
        []);

var services = new ServiceCollection();
string modelId;
if (isDemoMode)
{
    Console.WriteLine("Running in offline --demo mode with an illustrative deterministic provider (not a real model).");
    modelId = "offline-demo";
    services.AddSingleton<IDecisionInferenceProvider, OfflineDemoDecisionInferenceProvider>();
}
else
{
    Console.WriteLine("Sending one synthetic support ticket to the configured TypeSafe AI endpoint.");
    Console.WriteLine("Do not submit confidential or personal information to this sample.");
    modelId = "jev-latest";
    services.AddThemisJevDefaultDecisionInference()
        .ConfigureHttpClient(client => client.Timeout = TimeSpan.FromSeconds(30));
}

services.AddThemisDecisionRouter(new DecisionRouterOptions(modelId)
{
    RouteUnspecifiedRequestsToDefaultModel = true
});

await using var serviceProvider = services.BuildServiceProvider();
var router = serviceProvider.GetRequiredService<ThemisDecisionRouter>();
var result = await router.PredictSchemaAsync<SupportTriageSchema, SupportTicket>(
    new(
        ticket,
        Model: modelId,
        Task: "support-triage",
        Language: "en"),
    cancellationToken: CancellationToken.None);

Console.WriteLine($"Owning team: {result.Department} ({result.DepartmentConfidence:P0} confidence)");
Console.WriteLine($"Urgency: {result.UrgencyLabel} (level {result.UrgencyScore:0}, {result.UrgencyConfidence:P0} confidence)");
