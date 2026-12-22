using Microsoft.EntityFrameworkCore;
using SupportDesk.Data;
using SupportDesk.Data.Entities;
using SupportDesk.Workflows;

namespace SupportDesk.Endpoints
{
	public sealed record RefundDecisionRequest(bool? approved, string? comment = null);
	public sealed record PendingRefund(int RefundId, int OrderId, decimal Amount, string Reason, DateTime CreatedAt);

	public static class StaffRefundEndpoints
	{
		private const string StaffKeyHeader = "x-staff-key";
		private const int MaxCommentLength = 500; // matches RefundApprovalConfiguration

		public static IEndpointRouteBuilder MapStaffRefundEndpoints(
			this IEndpointRouteBuilder app)
		{
			var group = app.MapGroup("/staff/refunds");

			group.AddEndpointFilter(async (context, next) =>
			{
				var configuration = context.HttpContext.RequestServices.GetRequiredService<IConfiguration>();
				var expected = configuration["Staff:ApiKey"];
				var provided = context.HttpContext.Request.Headers[StaffKeyHeader].ToString();

				// Fails closed: with no key configured, every staff request is rejected.
				return !string.IsNullOrWhiteSpace(expected) && provided == expected
					? await next(context)
					: Results.Unauthorized();
			});

			group.MapGet("/pending", async (SupportDeskDbContext db, CancellationToken ct) =>
				Results.Ok(await db.Refunds
					.AsNoTracking()
					.Where(r => r.Status == RefundStatus.Pending)
					.OrderBy(r => r.CreatedAt)
					.Select(r => new PendingRefund(r.RefundId, r.OrderId, r.Amount, r.Reason, r.CreatedAt))
					.ToListAsync(ct)));

			group.MapPost("/{refundId:int}/decision", async Task<IResult> (
				int refundId,
				RefundDecisionRequest request,
				RefundWorkflowCoordinator workflows) =>
			{
				if (request.approved is not { } approved)
				{
					return Results.BadRequest(new { error = "Approved is required." });
				}

				if (request.comment?.Length > MaxCommentLength)
				{
					return Results.BadRequest(new { error = $"Comment cannot exceed {MaxCommentLength} characters." });
				}

				// The decision is not written to the database here. It is delivered to the waiting refund workflow,
				// whose ProcessRefund / RejectRefund executor records it. Only one decision can be delivered per refund.
				var delivered = await workflows.SubmitDecisionAsync(refundId, approved, request.comment);

				if (!delivered)
				{
					return Results.Conflict(new { error = $"No refund workflow is waiting for a decision on refund {refundId}. It may already be decided, or the API restarted while it was waiting." });
				}

				return Results.NoContent();
			});

			return app;
		}
	}
}
