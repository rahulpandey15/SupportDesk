namespace SupportDesk.Workflows;

// Every arrow (edge) in the refund workflow carries one of these messages.
// Each executor declares exactly one input type and one output type, which is how the framework
// knows which executors can be connected.

/// <summary>Workflow input. Built by the refund tools from what the customer asked for.</summary>
/// <param name="OrderItemId">Null for a full-order refund.</param>
public sealed record RefundWorkflowRequest(
	int CustomerId,
	int OrderId,
	int? OrderItemId,
	int? Quantity,
	string Reason);

/// <summary>Result of the business-rule checks. The workflow branches on <see cref="IsValid"/>.</summary>
public sealed record RefundValidation(
	RefundWorkflowRequest Request,
	bool IsValid,
	decimal Amount,
	int PaymentId,
	string? Error);

/// <summary>Sent OUT of the workflow through the RequestPort. Staff see this as the pending approval.</summary>
public sealed record StaffApprovalRequest(int RefundId, int OrderId, decimal Amount, string Reason);

/// <summary>Sent back INTO the workflow when a staff member decides.</summary>
public sealed record StaffDecision(int RefundId, bool Approved, string? Comment);

/// <summary>The final result, produced by every path through the workflow.</summary>
public sealed record RefundOutcome(int RefundId, int OrderId, decimal Amount, string Status, string Message);
