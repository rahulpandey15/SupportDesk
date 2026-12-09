using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Hosting.AGUI.AspNetCore;
using SupportDesk.Agents;
using SupportDesk.Services;

namespace SupportDesk.Endpoints
{
	public sealed record ChatRequest(string message, string? conversationId = null);
	public sealed record ChatResult<T>(T data, string conversationId);

	public static class ChatEndpoints
	{

		public static IEndpointRouteBuilder MapChatEndpoints(
			this IEndpointRouteBuilder app)
		{
			var group = app.MapGroup("/api/agents");


			group.MapGet("/", (IAgentRegistry registry) => Results.Ok(registry.List()));

			group.MapPost("/{agentName}/chat", async Task<IResult> (
		   string agentName,
		   ChatRequest request,
		   AgentChatService chat,
		   CancellationToken ct) =>
			{
				if (string.IsNullOrWhiteSpace(
					request.message))
				{
					return Results.BadRequest(new { error = "Message is required." });
				}

				var result = await chat.ChatAsync(agentName, request.conversationId, request.message, ct);

				return result is null
					? Results.NotFound(new { error = $"Unknown agent '{agentName}'." })
					: Results.Ok(new ChatResult<string>(result.Reply, result.ConversationId));
			});






			// AG-UI protocol (POST, Server-Sent Events). Mapped on app, not group, to keep the
			// /api/agui route; it stays under /api so CustomerContextMiddleware requires x-customer-id.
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
}
