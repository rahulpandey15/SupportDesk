using Microsoft.Agents.AI;
using SupportDesk.Http;

namespace SupportDesk.Sessions;

public sealed class AguiSessionStore(ISessionStore sessions, ICustomerContext customer, ILogger<AguiSessionStore> logger) : AgentSessionStore
{
	public override async ValueTask<AgentSession?> GetSessionAsync(
		AIAgent agent, AgentSessionStoreKey key, CancellationToken cancellationToken = default)
	{
		var sessionKey = ToSessionKey(key);
		var saved = await sessions.GetAsync(sessionKey, cancellationToken);
		logger.LogInformation("AG-UI GetSessionAsync {ConversationId}: {Result}", sessionKey.ConversationId, saved is null ? "miss" : "hit");
		return saved is { } state
			? await agent.DeserializeSessionAsync(state, cancellationToken: cancellationToken)
			: null;
	}

	public override async ValueTask SaveSessionAsync(
		AIAgent agent, AgentSessionStoreKey key, AgentSession session, CancellationToken cancellationToken = default)
	{
		var state = await agent.SerializeSessionAsync(session, cancellationToken: cancellationToken);
		var sessionKey = ToSessionKey(key);
		await sessions.SaveAsync(sessionKey, state, cancellationToken);
		logger.LogInformation("AG-UI SaveSessionAsync {ConversationId}", sessionKey.ConversationId);
	}

	public override ValueTask DeleteSessionAsync(
		AIAgent agent, AgentSessionStoreKey key, CancellationToken cancellationToken = default) =>
		ValueTask.CompletedTask; // Not used by the AG-UI endpoint; ISessionStore has no delete.

	
	private SessionKey ToSessionKey(AgentSessionStoreKey key)
	{
		var partitions = key.Partitions is null
			? string.Empty
			: string.Join(";", key.Partitions.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key}={p.Value}"));

		return new SessionKey(customer.GetCustomerId(), $"agui:{partitions}:{key.SessionId}");
	}
}
