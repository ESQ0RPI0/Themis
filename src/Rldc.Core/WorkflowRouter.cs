using Rldc.Common;
using Rldc.Common.Requests;
using Rldc.Core.Interfaces;

namespace Rldc.Core;

/// <summary>Selects and executes the first matching workflow.</summary>
/// <param name="workflows">Workflows considered in registration order.</param>
internal sealed class WorkflowRouter(IEnumerable<IWorkflow> workflows) : IWorkflowRouter
{
    private readonly IReadOnlyList<IWorkflow> _workflows =
        workflows?.ToArray() ?? throw new ArgumentNullException(nameof(workflows));

    /// <summary>Routes a request to a matching workflow.</summary>
    /// <param name="request">Request to route.</param>
    /// <param name="cancellationToken">Token used to cancel execution.</param>
    /// <returns>The workflow response.</returns>
    public Task<WorkflowResponse> RouteAsync(WorkflowRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var workflow = _workflows.FirstOrDefault(x => x.Matches(request))
            ?? throw new InvalidOperationException($"No workflow matches '{request.Name}'.");
        return workflow.ExecuteAsync(request, cancellationToken);
    }
}
