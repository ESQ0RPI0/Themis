using Rldc.Common;
namespace Rldc.Core;
public interface IWorkflowRouter { Task<WorkflowResponse> RouteAsync(WorkflowRequest request,CancellationToken cancellationToken=default); }
