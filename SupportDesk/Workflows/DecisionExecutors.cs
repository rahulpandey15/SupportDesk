using Microsoft.Agents.AI.Workflows;
using Microsoft.EntityFrameworkCore;
using SupportDesk.Data;
using SupportDesk.Data.Entities;

namespace SupportDesk.Workflows;

/// <summary>Step 4a. Staff approved: record the decision, then mark the refund processed and update the payment.</summary>
public sealed class ProcessRefundExecutor(IServiceScopeFactory scopes)
	: Executor<StaffDecision, RefundOutcome>("ProcessRefund")
{
	public override async ValueTask<RefundOutcome> HandleAsync(
		StaffDecision decision,
		IWorkflowContext context,
		CancellationToken cancellationToken = default)
	{
		await using var scope = scopes.CreateAsyncScope();
		var db = scope.ServiceProvider.GetRequiredService<SupportDeskDbContext>();

		var refund = await db.Refunds
			.Include(r => r.Approvals)
			.Include(r => r.Payment)
			.FirstAsync(r => r.RefundId == decision.RefundId, cancellationToken);

		DecisionRecorder.Apply(refund, ApprovalStatus.Approved, decision.Comment);

		// A real system would call the payment gateway here. The demo just updates our own records.
		refund.Status = RefundStatus.Processed;
		refund.ProcessedAt = DateTime.UtcNow;

		var processedSoFar = await db.Refunds
			.Where(r => r.PaymentId == refund.PaymentId && r.RefundId != refund.RefundId && r.Status == RefundStatus.Processed)
			.SumAsync(r => (decimal?)r.Amount, cancellationToken) ?? 0m;

		refund.Payment.Status = processedSoFar + refund.Amount >= refund.Payment.Amount
			? PaymentStatus.Refunded
			: PaymentStatus.PartiallyRefunded;

		await db.SaveChangesAsync(cancellationToken);

		return new RefundOutcome(refund.RefundId, refund.OrderId, refund.Amount, nameof(RefundStatus.Processed),
			$"Refund of {refund.Amount:0.00} for order {refund.OrderId} was approved and processed.");
	}
}

/// <summary>Step 4b. Staff rejected: record the decision and close the refund.</summary>
public sealed class RejectRefundExecutor(IServiceScopeFactory scopes)
	: Executor<StaffDecision, RefundOutcome>("RejectRefund")
{
	public override async ValueTask<RefundOutcome> HandleAsync(
		StaffDecision decision,
		IWorkflowContext context,
		CancellationToken cancellationToken = default)
	{
		await using var scope = scopes.CreateAsyncScope();
		var db = scope.ServiceProvider.GetRequiredService<SupportDeskDbContext>();

		var refund = await db.Refunds
			.Include(r => r.Approvals)
			.FirstAsync(r => r.RefundId == decision.RefundId, cancellationToken);

		DecisionRecorder.Apply(refund, ApprovalStatus.Rejected, decision.Comment);
		await db.SaveChangesAsync(cancellationToken);

		return new RefundOutcome(refund.RefundId, refund.OrderId, refund.Amount, nameof(RefundStatus.Rejected),
			$"Refund request for order {refund.OrderId} was rejected by staff.");
	}
}

/// <summary>Step 2 (invalid requests only). Turns a failed validation into a final outcome. No database writes.</summary>
public sealed class InvalidRequestExecutor()
	: Executor<RefundValidation, RefundOutcome>("InvalidRequest")
{
	public override ValueTask<RefundOutcome> HandleAsync(
		RefundValidation validation,
		IWorkflowContext context,
		CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(new RefundOutcome(
			RefundId: 0,
			validation.Request.OrderId,
			Amount: 0m,
			nameof(RefundStatus.Rejected),
			validation.Error ?? "The refund request is not valid."));
}

internal static class DecisionRecorder
{
	public const string DecidedBy = "staff-demo";

	public static void Apply(Refund refund, ApprovalStatus status, string? comment)
	{
		var approval = refund.Approvals.Single(a => a.Status == ApprovalStatus.Pending);
		approval.Status = status;
		approval.DecidedBy = DecidedBy;
		approval.DecidedAt = DateTime.UtcNow;
		approval.Comment = comment;

		refund.Status = status == ApprovalStatus.Approved ? RefundStatus.Approved : RefundStatus.Rejected;
	}
}
