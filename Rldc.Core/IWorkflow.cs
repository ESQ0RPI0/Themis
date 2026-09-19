using Rldc.Common;
namespace Rldc.Core;
public interface IWorkflow { string Name{get;} bool Matches(WorkflowRequest request); Task<WorkflowResponse> ExecuteAsync(WorkflowRequest request,CancellationToken cancellationToken=default); }
