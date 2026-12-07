using AGUI.Client;
using Microsoft.Extensions.AI;

namespace SupportDesk.Playground.Services;

public sealed class AguiClientFactory(IHttpClientFactory httpClientFactory)
{
	public const string HttpClientName = "SupportDeskAgui";

	public IChatClient Create(int customerId, string agentName = "support")
	{
		var http = httpClientFactory.CreateClient(HttpClientName);
		http.DefaultRequestHeaders.Add("x-customer-id", customerId.ToString());
		var endpoint = new Uri(http.BaseAddress!, $"api/agui/{agentName}").ToString();
		return new AGUIChatClient(new AGUIChatClientOptions(http, endpoint));
	}
}
