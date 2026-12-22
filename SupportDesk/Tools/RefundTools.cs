using SupportDesk.Data;
using SupportDesk.Data.Entities;
using SupportDesk.Http;
using Microsoft.EntityFrameworkCore;
using SupportDesk.Workflows;
using System.ComponentModel;

namespace SupportDesk.Tools
{
	public sealed record RefundRequestResult(
		int RefundId,
		int OrderId,
		decimal Amount,
		string Status,
		bool RequiresApproval,
		string Scope,
		string Message);

	public sealed record RefundStatusResult(
		int RefundId,
		int OrderId,
		decimal Amount,
		string Status,
		DateTimeOffset RequestedAt);

	public sealed class RefundTools
	{
		private readonly SupportDeskDbContext dbContext;
		private readonly ICustomerContext customer;
		private readonly RefundWorkflowCoordinator workflows;

		public RefundTools(SupportDeskDbContext dbContext, ICustomerContext customer, RefundWorkflowCoordinator workflows)
		{
			this.dbContext = dbContext;
			this.customer = customer;
			this.workflows = workflows;
		}

		[Description("Creates a refund request for the entire order for the signed-in customer. Use when user asks for full order refund.")]
		public Task<RefundRequestResult> RequestFullOrderRefundAsync(
			[Description("The numeric order ID (for example 1042).")]
			int orderId,
			[Description("Reason for refund request.")]
			string reason,
			CancellationToken cancellationToken) =>
			StartRefundWorkflowAsync(
				new RefundWorkflowRequest(customer.GetCustomerId(), orderId, null, null, reason),
				"FullOrder",
				cancellationToken);

		[Description("Creates a refund request for one item in an order for the signed-in customer. Use when user asks for partial refund of a specific line item.")]
		public Task<RefundRequestResult> RequestOrderItemRefundAsync(
			[Description("The numeric order ID (for example 1042).")]
			int orderId,
			[Description("The order item ID from that order.")]
			int orderItemId,
			[Description("Quantity of that item to refund.")]
			int quantity,
			[Description("Reason for refund request.")]
			string reason,
			CancellationToken cancellationToken) =>
			StartRefundWorkflowAsync(
				new RefundWorkflowRequest(customer.GetCustomerId(), orderId, orderItemId, quantity, reason),
				"OrderItem",
				cancellationToken);

		[Description("Returns the status of refund requests for a specific order that belongs to the signed-in customer. Use when the user asks whether a refund was approved, rejected or is still pending.")]
		public async Task<IReadOnlyList<RefundStatusResult>> GetRefundStatusAsync(
			[Description("The numeric order ID (for example 1042).")]
			int orderId,
			CancellationToken cancellationToken)
		{
			int customerId = customer.GetCustomerId();

			var refunds = await dbContext.Refunds
				.AsNoTracking()
				.Where(r => r.OrderId == orderId && r.Order.CustomerId == customerId)
				.OrderByDescending(r => r.CreatedAt)
				.ToListAsync(cancellationToken);

			return refunds
				.Select(r => new RefundStatusResult(
					r.RefundId,
					r.OrderId,
					r.Amount,
					r.Status.ToString(),
					r.CreatedAt))
				.ToList();
		}

		// The tool no longer validates or writes anything itself. It hands the request to the refund workflow,
		// which validates, creates the pending refund and pauses until staff decide (see SupportDesk.Workflows).
		private async Task<RefundRequestResult> StartRefundWorkflowAsync(
			RefundWorkflowRequest request,
			string scope,
			CancellationToken cancellationToken)
		{
			var result = await workflows.StartAsync(request, cancellationToken);

			return new RefundRequestResult(
				result.RefundId,
				result.OrderId,
				result.Amount,
				result.Status,
				result.AwaitingApproval,
				scope,
				result.AwaitingApproval
					? "Refund request created and sent for staff approval."
					: $"Refund request was not submitted: {result.Message}");
		}
	}

}
