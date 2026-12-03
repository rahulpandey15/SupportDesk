using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Hosting.AGUI.AspNetCore;
using SupportDesk.Agents;

namespace SupportDesk.Endpoints;

public static class AguiEndpoints
{
	/// <summary>
	/// Exposes the registered agents over the AG-UI protocol (POST, Server-Sent Events).
	/// The route lives under /api so CustomerContextMiddleware still requires x-customer-id.
	/// </summary>
	public static IEndpointRouteBuilder MapAguiEndpoints(this IEndpointRouteBuilder app)
	{
		// The selector runs per request and resolves the agent from the request scope, so the
		// scoped tools (OrderTools, RefundTools, ...) see the current customer's context.
		app.MapAGUIServer("/api/agui/{agentName}", httpContext =>
		{
			var agentName = httpContext.GetRouteValue("agentName") as string;
			var registry = httpContext.RequestServices.GetRequiredService<IAgentRegistry>();

			return agentName is not null && registry.TryGet(agentName, out AIAgent agent) ? agent : null;
		});

		return app;
	}
}
