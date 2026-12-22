using System.Collections.Concurrent;
using Microsoft.Agents.AI.Workflows;

namespace SupportDesk.Workflows;

/// <summary>What the caller learns once the workflow has either paused for staff or finished.</summary>
public sealed record RefundWorkflowStartResult(
	int RefundId,
	int OrderId,
	decimal Amount,
	string Status,
	bool AwaitingApproval,
	string Message);

/// <summary>
/// Runs refund workflows and keeps the ones waiting for staff alive.
///
/// A workflow run that is waiting on a RequestPort is just an in-memory object. This singleton holds it
/// (keyed by refund id) so a later HTTP call from staff can send the response and let it continue.
/// Because it is in memory, a restart loses waiting runs. Checkpointing is how you would fix that.
/// </summary>
public sealed class RefundWorkflowCoordinator(
	IServiceScopeFactory scopes,
	ILogger<RefundWorkflowCoordinator> logger)
{
	private sealed record PendingApproval(StreamingRun Run, ExternalRequest Request);

	private readonly ConcurrentDictionary<int, PendingApproval> pending = new();

	/// <summary>
	/// Starts a workflow and returns as soon as it reaches a resting point:
	/// either waiting for staff (valid request) or finished (invalid request).
	/// </summary>
	public async Task<RefundWorkflowStartResult> StartAsync(RefundWorkflowRequest request, CancellationToken cancellationToken)
	{
		var workflow = RefundWorkflowFactory.Build(scopes, logger);
		var started = new TaskCompletionSource<RefundWorkflowStartResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		// The run keeps going after this method returns (it waits for staff), so it must not be tied to the
		// request's cancellation token.
		_ = Task.Run(() => RunAsync(workflow, request, started), CancellationToken.None);

		return await started.Task.WaitAsync(cancellationToken);
	}

	/// <summary>Delivers a staff decision to the waiting workflow. Returns false if no workflow is waiting.</summary>
	public async Task<bool> SubmitDecisionAsync(int refundId, bool approved, string? comment)
	{
		// TryRemove also guarantees only one staff member can decide a given refund.
		if (!pending.TryRemove(refundId, out var waiting))
			return false;

		var decision = new StaffDecision(refundId, approved, comment);
		await waiting.Run.SendResponseAsync(waiting.Request.CreateResponse(decision));
		return true;
	}

	private async Task RunAsync(Workflow workflow, RefundWorkflowRequest request, TaskCompletionSource<RefundWorkflowStartResult> started)
	{
		var refundId = 0;
		try
		{
			await using StreamingRun run = await InProcessExecution.RunStreamingAsync(workflow, request);

			// The stream is the live feed of everything that happens. It stays open while the workflow
			// waits for staff and continues once SendResponseAsync is called.
			await foreach (WorkflowEvent evt in run.WatchStreamAsync())
			{
				switch (evt)
				{
					case ExecutorInvokedEvent invoked:
						logger.LogInformation("Refund workflow: {Executor} started", invoked.ExecutorId);
						break;

					case ExecutorCompletedEvent completed:
						logger.LogInformation("Refund workflow: {Executor} completed", completed.ExecutorId);
						break;

					case ExecutorFailedEvent failed:
						logger.LogError(failed.Data, "Refund workflow: {Executor} failed", failed.ExecutorId);
						break;

					case RequestInfoEvent requestInfo when requestInfo.Request.TryGetDataAs(out StaffApprovalRequest? approval):
						// The workflow has paused and is waiting for staff.
						refundId = approval.RefundId;
						pending[refundId] = new PendingApproval(run, requestInfo.Request);
						logger.LogInformation("Refund workflow: refund {RefundId} waiting for staff approval", refundId);
						started.TrySetResult(new RefundWorkflowStartResult(
							approval.RefundId, approval.OrderId, approval.Amount,
							nameof(Data.Entities.RefundStatus.Pending), true,
							"Refund request created for approval."));
						break;

					case WorkflowOutputEvent output when output.Is(out RefundOutcome? outcome):
						// First output for an invalid request ends the run before any pause.
						started.TrySetResult(new RefundWorkflowStartResult(
							outcome.RefundId, outcome.OrderId, outcome.Amount, outcome.Status, false, outcome.Message));
						break;
				}
			}
		}
		catch (Exception ex)
		{
			logger.LogError(ex, "Refund workflow failed");
			started.TrySetException(ex);
		}
		finally
		{
			if (refundId != 0)
				pending.TryRemove(refundId, out _);

			started.TrySetException(new InvalidOperationException("The refund workflow ended without a result."));
		}
	}
}
