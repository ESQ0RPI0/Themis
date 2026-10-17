# Themis.Engine

`Themis.Engine` is an in-repository orchestration and example layer over the
existing Themis decision router. It is not prepared for NuGet packaging.

## Attributes

`IgnoreAttribute` prevents mapping on a type or member.
`PermissiveAttribute` is the parameterless abstract base for attributes that
make targets available to mapping rules; `MappingAttribute` is the sealed
direct-use form. Scenario names come from required `CreateMap(key)` calls;
attributes provide eligibility and enforced behavior, not fixed question
text, answer values, or runtime options.

- `[IncludePreviousResults]` wraps each request's state with every answer
  already produced in the current handler call.
- `[RepeatAndAverage(n)]` reruns the member request `n` times and averages the
  numeric fields of matching `ScoreAnswer` results.
- A required scenario key selects a registered mapping and cannot bypass
  either enforced behavior.

## Mapping and handling

Register Themis services and Engine services. Configure a named scenario by
selecting an input member and supplying a callback that creates its decision
request. The callback can resolve runtime criteria and other application
services from the `IServiceProvider` supplied by its overload.

```csharp
[Mapping]
public sealed record Ticket(string Id, string Description);

services.AddThemis(options => options.Model = "laya-production");
services.AddThemisEngine();

var ticket = new Ticket("T-42", "Customer cannot access the account.");
services.AddScoped(_ => new TicketQueueOptions(["billing", "support"]));
var mapper = serviceProvider.GetRequiredService<IThemisMapper<Ticket>>();
mapper.CreateMap("triage")
    .ForMember(ticket => ticket.Description)
    .Map((ticket, description, _, services) =>
    {
        var choices = services.GetRequiredService<TicketQueueOptions>().Queues;
        var request = new DecisionRequest(
            JsonSerializer.SerializeToElement(new { ticket.Id, description }),
            "Which queue should handle this ticket?",
            new Dictionary<string, QuestionDefinition>
            {
                ["queue"] = new(
                    QuestionType.Choice,
                    "Select the best queue.",
                    JsonSerializer.SerializeToElement(choices))
            });
        return new ThemisMappingContract<Ticket>(request, "queue");
    })
    .Complete();

using var engineScope = serviceProvider.CreateScope();
var result = await engineScope.ServiceProvider.GetRequiredService<IThemisHandler>()
    .HandleOneDetailedAsync(ticket, "triage");
```

`TicketQueueOptions` is an application-owned scoped service containing the
available routing choices.

Each `ThemisMappingContract<TInput>` carries its `DecisionRequest`, an answer
selector that returns a `DecisionAnswer` subtype, and optional pre-handling
check and post-handling callback. The pre-handling check receives
the active scope's `IServiceProvider` and a snapshot of answers already
handled; returning `false` skips that mapped request. The post-handling
callback receives the completed mapping result, the same `IServiceProvider`,
and a snapshot including the new answer. It may return
`ThemisCommandDirective.BreakCurrentSequence`. Both checks are exposed on
`ThemisMappingResult<TInput>` and evaluated by the scoped command service. The processor
stops that command's input enumeration and continues with later queued
commands when directed to break.

`CreateMap(key)` requires a scenario key. Configure each property separately
with `.Map(...)` and optional `.PreHandling(...)` / `.PostHandling(...)`, then
call `.Complete()` to add that member's mapping contract factory to the named
scenario. The returned mapping builder can then configure another property
under the same key. `IThemisMapper<TInput>` is an open-generic DI service, so
each closed input type receives its own mapper instance.

When a call key is omitted, the Engine can infer the mapping only if exactly
one scenario is registered for that input type. If multiple scenarios exist,
provide the desired key explicitly.

## Stored decision definitions

Stored decisions can be enabled in addition to code-defined member mappings.
They are disabled by default. Definitions are grouped by the same scenario key
and the full input type name, and each definition targets a public property or
field whose input type or member has a permissive mapping attribute.

```csharp
services.AddThemisEngine(options => options.EnableStoredDecisionMappings = true);
services.AddThemisEngineJsonDecisionStorage("data/decisions.json");
```

The JSON store implements `IThemisDecisionDefinitionStore` with asynchronous
get, add, update, and delete operations. Applications can register another
implementation for databases or other storage. Stored definitions contain a
decision key, input type, mapping key, member name, central question, answer
key, and question definitions with declarative criteria. They are appended to
the code-defined mappings; duplicate decision keys within a scenario are
rejected rather than replacing existing definitions. Use an explicit scenario
key when a scenario exists only in storage.

By default, the current input is placed in `DecisionRequest.Extras.context`
for a stored decision, while its state is an empty JSON object. To construct
requests using a different state/extras shape or runtime answer criteria,
include a `resolverKey` and register an `IThemisStoredDecisionResolver<TInput>`
for that key. The resolver is resolved from the active processing scope and can
use application services.

`IThemisDecisionDefinitionProvider` is a vendor-neutral population boundary.
Application code can call its implementation with a
`ThemisDecisionPopulationRequest`, then persist the generated definitions
through `IThemisDecisionDefinitionStore`. The Engine does not call an LLM or
generate definitions automatically; applications choose and operate their own
LLM, SLM, or other process.
