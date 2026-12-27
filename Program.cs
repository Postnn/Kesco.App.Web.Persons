using Clayzor.Lib.DALC;
using Clayzor.Lib.Entities.MedicalTests;
using Clayzor.Lib.Entities.Persons;
using Clayzor.Lib.Web.Controls;
using Clayzor.Lib.Web.Controls.Components.Presence;
using Clayzor.Lib.Web.Controls.Services;
using Clayzor.Lib.Web.Controls.Themes;
using Clayzor.Lib.Web.Settings;
using Clayzor.Lib.Web.DBSelect.Employees;
using Clayzor.Lib.Web.DBSelect.Persons;
using Kesco.App.Web.Persons.Components;
using Kesco.App.Web.Persons.Services;
using Microsoft.AspNetCore.Authentication.Negotiate;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.DataProtection;
using MudBlazor.Extensions;
using MudBlazor.Extensions.Options;
using MudBlazor.Services;

var configDirectory = Environment.GetEnvironmentVariable("CLAYZOR_CONFIG");
ClayCorporateCulture.Apply(configDirectory);

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddClayDeployment(builder.Environment.ContentRootPath, configDirectory)
    .AddEnvironmentVariables();
builder.Configuration.RequireConnection(builder.Configuration["ClayGrid:Dynamic:ConnectionStringName"] ?? "DS_person");
var claySettings = builder.Configuration.BindClaySettings();
builder.Services.AddSingleton(claySettings);
DapperColumnMapper.Initialize();

builder.Services.AddScoped<ClayErrorService>();
builder.Services.AddScoped<ISqlErrorHandler>(sp => sp.GetRequiredService<ClayErrorService>());
builder.Services.AddScoped<DbManager>(sp => new DbManager(claySettings.ConnectionString,
    sp.GetRequiredService<ISqlErrorHandler>(), impersonationIdentityResolver: () => ClaySqlWindowsIdentity.ResolveAsync(sp)));
DbManager NamedDatabase(IServiceProvider scope, string name) =>
    new(builder.Configuration.RequireConnection(name), scope.GetRequiredService<ISqlErrorHandler>(),
        impersonationIdentityResolver: () => ClaySqlWindowsIdentity.ResolveAsync(scope));
builder.Services.AddKeyedScoped<DbManager>("DS_user", (scope, _) => NamedDatabase(scope, "DS_user"));
builder.Services.AddKeyedScoped<DbManager>("DS_person", (scope, _) => NamedDatabase(scope, "DS_person"));
builder.Services.AddKeyedScoped<DbManager>("DS_doc", (scope, _) => NamedDatabase(scope, "DS_doc"));
if (!string.IsNullOrWhiteSpace(builder.Configuration.GetConnectionString("DS_Buh")))
    builder.Services.AddKeyedScoped<DbManager>("DS_Buh", (scope, _) => NamedDatabase(scope, "DS_Buh"));
builder.Services.AddTransient(scope => new PersonSelectDataSource(NamedDatabase(scope, "DS_person")));
builder.Services.AddKeyedScoped<PersonFilterLookupDataSource>("project", (scope, _) =>
    new(NamedDatabase(scope, "DS_person"), PersonFilterLookupKind.BusinessProject));
builder.Services.AddKeyedScoped<PersonFilterLookupDataSource>("country", (scope, _) =>
    new(NamedDatabase(scope, "DS_user"), PersonFilterLookupKind.Country));
builder.Services.AddKeyedScoped<PersonFilterLookupDataSource>("theme", (scope, _) =>
    new(NamedDatabase(scope, "DS_person"), PersonFilterLookupKind.Theme));
builder.Services.AddKeyedScoped<PersonFilterLookupDataSource>("incorporationForm", (scope, _) =>
    new(NamedDatabase(scope, "DS_person"), PersonFilterLookupKind.IncorporationForm));
builder.Services.AddScoped(scope => new EmployeeSelectDataSource(scope.GetRequiredKeyedService<DbManager>("DS_user")));
builder.Services.AddClayEntityPresence();
builder.Services.AddScoped<ClayDbReconnectService>();
builder.Services.AddScoped<ClayFormWindowService>();
builder.Services.AddScoped<ClaySelectAdvancedSearchService>();
builder.Services.AddSingleton<ClayDialogRegistry>();
builder.Services.AddScoped<PersonDialogCoordinator>();
builder.Services.AddScoped<Clayzor.Lib.Entities.Persons.PersonEditorSession>();
builder.Services.AddScoped<PersonSelectionSession>();
builder.Services.AddScoped<PersonTypeSelectionSession>();
builder.Services.AddScoped<PersonSaveOperationSession>();
var draftSettings = builder.Configuration.BindClayDraftSettings();
builder.Services.AddSingleton(draftSettings);
builder.Services.AddScoped<ClayDraftService>();

builder.Services.AddAuthentication(NegotiateDefaults.AuthenticationScheme).AddNegotiate();
builder.Services.AddAuthorization(options => options.FallbackPolicy = options.DefaultPolicy);
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddInventoryThemePreferences(async sp =>
    (await sp.GetRequiredService<AuthenticationStateProvider>().GetAuthenticationStateAsync()).User,
    sp => new ClayAppSettings { ConnectionString = sp.GetRequiredService<IConfiguration>().RequireConnection("DS_user") });

builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddMudServices();
builder.Services.AddMudExtensions(cfg => cfg.WithDefaultDialogOptions(d =>
{
    d.DragMode = MudDialogDragMode.Simple;
    d.Animations = [];
    d.AnimateClose = false;
}));
builder.Services.AddHttpContextAccessor();

if (builder.Configuration["ClayKeys:Directory"] is { Length: > 0 } keys)
{
    builder.Services.AddDataProtection()
        .PersistKeysToFileSystem(new DirectoryInfo(keys))
        .SetApplicationName("Kesco.App.Web.Persons");
}

var app = builder.Build();
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseClayStaticFiles();
app.UseAntiforgery();
app.UseAuthentication();
app.UseAuthorization();
if (draftSettings.Enabled)
    DraftKeyEndpoint.Map(app);
PersonDialogEndpoints.Map(app);
PersonInfoEndpoints.Map(app);
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
app.Run();
