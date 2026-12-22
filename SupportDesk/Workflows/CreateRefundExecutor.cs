using Microsoft.Agents.AI.Workflows;
using SupportDesk.Data;
using SupportDesk.Data.Entities;

namespace SupportDesk.Workflows;

/// <summary>
/// Step 2 (valid requests only). Persists the pending Refund + RefundApproval rows.
/// Its output is the request type of the staff-approval RequestPort, so the next edge pauses the workflow.
/// </summary>
public sealed class CreateRefundExecutor(IServiceScopeFactory scopes)
	: Executor<RefundValidation, StaffApprovalRequest>("CreateRefund")
{
	public override async ValueTask<StaffApprovalRequest> HandleAsync(
		RefundValidation validation,
		IWorkflowContext context,
		CancellationToken cancellationToken = default)
	{
		var request = validation.Request;

		await using var scope = scopes.CreateAsyncScope();
		var db = scope.ServiceProvider.GetRequiredService<SupportDeskDbContext>();

		var reason = string.IsNullOrWhiteSpace(request.Reason)
			? (request.OrderItemId is null ? "Customer requested full order refund." : "Customer requested item-level refund.")
			: request.Reason;

		var refund = new Refund
		{
			OrderId = request.OrderId,
			PaymentId = validation.PaymentId,
			Amount = validation.Amount,
			Reason = reason,
			Status = RefundStatus.Pending,
			RequiresApproval = true,
			CreatedAt = DateTime.UtcNow
		};

		db.Refunds.Add(refund);
		db.Set<RefundApproval>().Add(new RefundApproval
		{
			Refund = refund,
			Status = ApprovalStatus.Pending,
			RequestedAt = DateTime.UtcNow
		});

		await db.SaveChangesAsync(cancellationToken);

		return new StaffApprovalRequest(refund.RefundId, refund.OrderId, refund.Amount, refund.Reason);
	}
}
