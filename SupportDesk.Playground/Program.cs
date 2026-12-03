using SupportDesk.Playground.Components;
using SupportDesk.Playground.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddScoped<UserSession>();

builder.Services.AddHttpClient<ApiClient>((services, client) =>
{
    var configuration = services.GetRequiredService<IConfiguration>();
    var baseUrl = configuration["Api:BaseUrl"];

    if (string.IsNullOrWhiteSpace(baseUrl))
    {
        throw new InvalidOperationException("Configuration value 'Api:BaseUrl' is required.");
    }

    client.BaseAddress = new Uri(baseUrl);
});

// AG-UI client (Human-in-the-loop demo page). SSE responses are long-lived, so no request timeout.
builder.Services.AddHttpClient(AguiClientFactory.HttpClientName, (services, client) =>
{
    var configuration = services.GetRequiredService<IConfiguration>();
    client.BaseAddress = new Uri(configuration["Api:BaseUrl"]
        ?? throw new InvalidOperationException("Configuration value 'Api:BaseUrl' is required."));
    client.Timeout = Timeout.InfiniteTimeSpan;
});
builder.Services.AddScoped<AguiClientFactory>();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();

app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
