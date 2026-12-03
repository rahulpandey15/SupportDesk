using Microsoft.Agents.AI;
using SupportDesk.Http;

namespace SupportDesk.Sessions;

/// <summary>
/// Adapts the existing SQL-backed <see cref="ISessionStore"/> to the Agent Framework
/// <see cref="AgentSessionStore"/> contract, so AG-UI threads are persisted in the same
/// AgentSessions table as the REST chat endpoint.
/// Persisting the session is what lets a human-in-the-loop run pause (interrupt) on one HTTP
/// request and resume on a later one with the pending tool call still known to the agent.
/// </summary>
public sealed class AguiSessionStore(ISessionStore sessions, ICustomerContext customer) : AgentSessionStore
{
	public override async ValueTask<AgentSession?> GetSessionAsync(
		AIAgent agent, AgentSessionStoreKey key, CancellationToken cancellationToken = default)
	{
		var saved = await sessions.GetAsync(ToSessionKey(key), cancellationToken);
		return saved is { } state
			? await agent.DeserializeSessionAsync(state, cancellationToken: cancellationToken)
			: null;
	}

	public override async ValueTask SaveSessionAsync(
		AIAgent agent, AgentSessionStoreKey key, AgentSession session, CancellationToken cancellationToken = default)
	{
		var state = await agent.SerializeSessionAsync(session, cancellationToken: cancellationToken);
		await sessions.SaveAsync(ToSessionKey(key), state, cancellationToken);
	}

	public override ValueTask DeleteSessionAsync(
		AIAgent agent, AgentSessionStoreKey key, CancellationToken cancellationToken = default) =>
		ValueTask.CompletedTask; // Not used by the AG-UI endpoint; ISessionStore has no delete.

	/// <summary>
	/// Every partition (agent name, isolation key) is part of the session identity, so it is folded
	/// into the conversation id. The "agui:" prefix keeps these rows apart from REST conversations.
	/// </summary>
	private SessionKey ToSessionKey(AgentSessionStoreKey key)
	{
		var partitions = key.Partitions is null
			? string.Empty
			: string.Join(";", key.Partitions.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key}={p.Value}"));

		return new SessionKey(customer.GetCustomerId(), $"agui:{partitions}:{key.SessionId}");
	}
}
