using Rldc.Common;
namespace Rldc.Core;
public sealed class WorkflowRouter(IEnumerable<IWorkflow> workflows):IWorkflowRouter
{
    private readonly IReadOnlyList<IWorkflow> _workflows=workflows?.ToArray()??throw new ArgumentNullException(nameof(workflows));
    public Task<WorkflowResponse> RouteAsync(WorkflowRequest request,CancellationToken cancellationToken=default){ArgumentNullException.ThrowIfNull(request);return (_workflows.FirstOrDefault(x=>x.Matches(request))??throw new InvalidOperationException($"No workflow matches '{request.Name}'.")).ExecuteAsync(request,cancellationToken);}
}
