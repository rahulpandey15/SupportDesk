using Microsoft.Agents.AI.Workflows;
using Microsoft.EntityFrameworkCore;
using SupportDesk.Data;
using SupportDesk.Data.Entities;

namespace SupportDesk.Workflows;

/// <summary>
/// Step 1. Applies the refund business rules (returnable, return window, quantity, remaining amount).
/// Never throws for a rule violation: it reports it in the result so the workflow can route on it.
/// </summary>
public sealed class ValidateRefundExecutor(IServiceScopeFactory scopes)
	: Executor<RefundWorkflowRequest, RefundValidation>("ValidateRefund")
{
	public override async ValueTask<RefundValidation> HandleAsync(
		RefundWorkflowRequest request,
		IWorkflowContext context,
		CancellationToken cancellationToken = default)
	{
		// Executors outlive a single HTTP request, so each one opens its own DI scope for the DbContext.
		await using var scope = scopes.CreateAsyncScope();
		var db = scope.ServiceProvider.GetRequiredService<SupportDeskDbContext>();

		RefundValidation Invalid(string error) => new(request, false, 0m, 0, error);

		var order = await db.Orders
			.AsNoTracking()
			.Include(o => o.Items).ThenInclude(i => i.Product)
			.FirstOrDefaultAsync(o => o.CustomerId == request.CustomerId && o.OrderId == request.OrderId, cancellationToken);

		if (order is null)
			return Invalid($"Order {request.OrderId} was not found for the signed-in customer.");

		decimal amount;
		if (request.OrderItemId is null)
		{
			// Full-order refund.
			if (order.Items.Count == 0)
				return Invalid("The order has no items to refund.");
			if (order.Items.Any(i => !i.Product.IsReturnable))
				return Invalid("One or more items in this order are not returnable.");
			if (order.Items.Any(i => DateTime.UtcNow > order.OrderDate.AddDays(i.Product.ReturnWindowDays)))
				return Invalid("The return window has expired for one or more items in this order.");

			amount = order.TotalAmount;
		}
		else
		{
			// Single line-item refund.
			var quantity = request.Quantity ?? 0;
			if (quantity <= 0)
				return Invalid("Quantity must be greater than zero.");

			var item = order.Items.FirstOrDefault(i => i.OrderItemId == request.OrderItemId);
			if (item is null)
				return Invalid($"Order item {request.OrderItemId} was not found in order {request.OrderId}.");
			if (!item.Product.IsReturnable)
				return Invalid($"{item.Product.Name} is not returnable.");
			if (DateTime.UtcNow > order.OrderDate.AddDays(item.Product.ReturnWindowDays))
				return Invalid("The return window has expired for this item.");
			if (quantity > item.Quantity)
				return Invalid($"Refund quantity cannot exceed the purchased quantity ({item.Quantity}).");

			amount = item.UnitPrice * quantity;
		}

		var payment = await db.Set<Payment>()
			.AsNoTracking()
			.FirstOrDefaultAsync(p => p.OrderId == request.OrderId, cancellationToken);
		if (payment is null)
			return Invalid($"No payment was found for order {request.OrderId}.");

		var alreadyRequested = await db.Refunds
			.Where(r => r.OrderId == request.OrderId && r.Status != RefundStatus.Rejected)
			.SumAsync(r => (decimal?)r.Amount, cancellationToken) ?? 0m;
		if (alreadyRequested + amount > order.TotalAmount)
			return Invalid("The refund request exceeds the remaining refundable amount for this order.");

		return new RefundValidation(request, true, amount, payment.PaymentId, null);
	}
}
