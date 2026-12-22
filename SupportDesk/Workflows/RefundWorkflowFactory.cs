using Microsoft.Agents.AI.Workflows;

namespace SupportDesk.Workflows;

/// <summary>
/// Wires the executors together with edges. Reading this file top to bottom is the whole refund process:
///
///   ValidateRefund --valid----> CreateRefund --> [StaffApproval port] --approved--> ProcessRefund --\
///        |                                              |                                            +--> NotifyCustomer
///        |                                              +--rejected--> RejectRefund ----------------/
///        +--invalid--> InvalidRequest ----------------------------------------------------------------/
/// </summary>
public static class RefundWorkflowFactory
{
	/// <summary>
	/// The workflow pauses here. Anything sent to the port leaves the workflow as an ExternalRequest,
	/// and the workflow resumes when an ExternalResponse of the response type is supplied.
	/// </summary>
	public static readonly RequestPort StaffApprovalPort =
		RequestPort.Create<StaffApprovalRequest, StaffDecision>("StaffApproval");

	public static Workflow Build(IServiceScopeFactory scopes, ILogger logger)
	{
		var validate = new ValidateRefundExecutor(scopes);
		var create = new CreateRefundExecutor(scopes);
		var invalid = new InvalidRequestExecutor();
		var process = new ProcessRefundExecutor(scopes);
		var reject = new RejectRefundExecutor(scopes);
		var notify = new NotifyCustomerExecutor(logger);

		return new WorkflowBuilder(validate)
			// Conditional edges: the predicate decides which edge receives the message.
			.AddEdge<RefundValidation>(validate, create, v => v is { IsValid: true })
			.AddEdge<RefundValidation>(validate, invalid, v => v is { IsValid: false })

			// Direct edge into the request port: the workflow now waits for staff.
			.AddEdge(create, StaffApprovalPort)

			// The port's response type is StaffDecision, so we can branch on it.
			.AddEdge<StaffDecision>(StaffApprovalPort, process, d => d is { Approved: true })
			.AddEdge<StaffDecision>(StaffApprovalPort, reject, d => d is { Approved: false })

			// Fan-in: three different paths end in the same final step.
			.AddEdge(process, notify)
			.AddEdge(reject, notify)
			.AddEdge(invalid, notify)

			.WithOutputFrom(notify)
			.Build();
	}
}
