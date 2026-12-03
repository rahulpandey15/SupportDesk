using AGUI.Client;
using Microsoft.Extensions.AI;

namespace SupportDesk.Playground.Services;

/// <summary>
/// Creates an AG-UI <see cref="IChatClient"/> bound to one customer.
/// AGUIChatClient speaks the AG-UI protocol (POST + Server-Sent Events) and maps AG-UI interrupts to
/// <see cref="ToolApprovalRequestContent"/>, and <see cref="ToolApprovalResponseContent"/> back to
/// AG-UI resume entries, so the UI only deals with standard Microsoft.Extensions.AI types.
/// </summary>
public sealed class AguiClientFactory(IHttpClientFactory httpClientFactory)
{
	public const string HttpClientName = "SupportDeskAgui";

	public IChatClient Create(int customerId, string agentName = "support")
	{
		// Clients from IHttpClientFactory are cheap and the handler is pooled; disposing is not required.
		var http = httpClientFactory.CreateClient(HttpClientName);

		// Required by the API's CustomerContextMiddleware on every request, including the resume (approval) request.
		http.DefaultRequestHeaders.Add("x-customer-id", customerId.ToString());

		var endpoint = new Uri(http.BaseAddress!, $"api/agui/{agentName}").ToString();
		return new AGUIChatClient(new AGUIChatClientOptions(http, endpoint));
	}
}
