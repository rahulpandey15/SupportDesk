using Microsoft.Agents.AI.Workflows;

namespace SupportDesk.Workflows;

/// <summary>
/// Final step. Every path (invalid, rejected, processed) converges here, which is a "fan-in" of three edges.
/// The demo only logs; a real system would send an email or push notification.
/// It yields the outcome as the workflow's output.
/// </summary>
public sealed class NotifyCustomerExecutor(ILogger logger)
	: Executor<RefundOutcome>("NotifyCustomer")
{
	public override async ValueTask HandleAsync(
		RefundOutcome outcome,
		IWorkflowContext context,
		CancellationToken cancellationToken = default)
	{
		logger.LogInformation("Notify customer: {Message}", outcome.Message);
		await context.YieldOutputAsync(outcome, cancellationToken);
	}
}
