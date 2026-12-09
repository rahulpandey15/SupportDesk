using Microsoft.Agents.AI.Hosting;

namespace SupportDesk.Http;

/// <summary>
/// Partitions AG-UI sessions per customer so one customer cannot resume another customer's thread
/// just by knowing its thread id.
/// NOTE: the customer id comes from the x-customer-id header, which is fine for this demo but is not
/// trusted identity. In production, derive it from an authenticated principal (claims) instead.
/// </summary>
public sealed class CustomerIsolationKeyProvider(IHttpContextAccessor httpContextAccessor) : AgentIsolationKeyProvider
{
	public override ValueTask<string?> GetIsolationKeyAsync(CancellationToken cancellationToken = default)
	{
		var value = httpContextAccessor.HttpContext?.Request.Headers[CustomerContextMiddleware.HeaderName].ToString();
		return ValueTask.FromResult(string.IsNullOrWhiteSpace(value) ? null : $"customer:{value}");
	}
}
