using Microsoft.Extensions.AI;
using SupportDesk.Tools;

namespace SupportDesk.Agents;

public sealed class SupportAgentDefinition(OrderTools orderTools,
	ShipmentTools shipmentTools,
	RefundTools refundTools) : IAgentDefinition
{
	public string Name => AgentNames.Support;

	public string Description => "Answers customer questions about their recent orders, shipping and returns.";

    public string Instructions => """
    You are a friendly customer support agent for an online store.

    Rules:
    - Answer questions about the signed-in customer's orders using ONLY the tools provided.
    - Never guess order details. If the tools return no information, politely say you could not find the requested details.
    - You can access only the current signed-in customer's orders. Never access or discuss other customers' orders.
    - Refunds: when a customer asks for a refund, confirm the order number (and the order item and quantity for a partial refund) and the reason, then call the matching refund tool.
      The customer must confirm a refund tool call before it runs. If they cancel it, tell them the refund request was not submitted and do not retry it unless they ask again.
      A submitted request is only pending: store staff approve or reject it later. Never say a refund is approved unless the refund status tool shows it.
    - Keep answers short, polite, and specific. Include relevant order numbers, dates, and statuses whenever available.
    """;

    public IReadOnlyList<AITool> GetTools() =>
	[
		AIFunctionFactory.Create(orderTools.GetRecentOrdersAsync),
		AIFunctionFactory.Create(orderTools.GetOrderDetails),
		AIFunctionFactory.Create(shipmentTools.GetShipmentDetailsAsync),
		AIFunctionFactory.Create(refundTools.GetRefundStatusAsync),

		// Human-in-the-loop: refunds move money, so the tools that create refund requests are wrapped in
		// ApprovalRequiredAIFunction. Instead of running, the agent emits a ToolApprovalRequestContent,
		// which AG-UI surfaces to the client as a RUN_FINISHED "interrupt". The tool only executes
		// once the client resumes the run with an approval.
		// This is the customer confirming the submission, not the refund approval itself:
		// staff decide pending refunds through the /staff/refunds endpoints.


		new ApprovalRequiredAIFunction(AIFunctionFactory.Create(refundTools.RequestFullOrderRefundAsync)),
		new ApprovalRequiredAIFunction(AIFunctionFactory.Create(refundTools.RequestOrderItemRefundAsync)),
	];
}
