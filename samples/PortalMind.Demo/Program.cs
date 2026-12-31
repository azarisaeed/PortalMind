using PortalMind;
using PortalMind.Demo.Components;
using PortalMind.Demo.Workspaces;

const string demoProfile = "demo";
var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddAuthorization();
builder.Services.AddSingleton(new BusinessCatalog(builder.Configuration));

var assistant = builder.Configuration.GetSection("Assistant");
var endpoint = assistant["Endpoint"];
var model = assistant["Model"];
if (string.IsNullOrWhiteSpace(endpoint) && string.IsNullOrWhiteSpace(model))
{
    builder.Services.AddPortalMindProfile<DemoContextProvider, DemoResponder>(demoProfile);
}
else
{
    builder.Services.AddPortalMindOpenAi<DemoContextProvider>(new Uri(endpoint!), model!, assistant["ApiKey"], demoProfile);
}

var app = builder.Build();
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}

app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseAuthorization();
app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
app.MapPortalMindProfile(demoProfile, "/b/{businessId}/portalmind").AllowAnonymous();

app.Run();
