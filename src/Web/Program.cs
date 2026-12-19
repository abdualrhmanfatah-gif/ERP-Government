using ERP_Government.Infrastructure.Data;
using ERP_Government.Web.Security;
using Scalar.AspNetCore;

var startupStopwatch = System.Diagnostics.Stopwatch.StartNew();
var builder = WebApplication.CreateBuilder(args);

// Temporary diagnostics for the delay between app.Run and Kestrel listening.
builder.Logging.AddFilter("Microsoft.AspNetCore.Server.Kestrel", Microsoft.Extensions.Logging.LogLevel.Debug);
builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", Microsoft.Extensions.Logging.LogLevel.Debug);
builder.Logging.AddFilter("Microsoft.Extensions.Hosting.Internal.Host", Microsoft.Extensions.Logging.LogLevel.Debug);

// Add services to the container.
builder.AddServiceDefaults();

builder.AddApplicationServices();
builder.AddInfrastructureServices();
builder.AddWebServices();

// QuestPDF requires an explicitly selected license before generating PDFs.
// The license is configured only when present so unrelated startup tasks,
// such as OpenAPI generation, do not depend on PDF export configuration.
var questPdfLicenseName = builder.Configuration["QuestPdf:License"];
if (!string.IsNullOrWhiteSpace(questPdfLicenseName))
{
    ERP_Government.Infrastructure.Services.PdfReportExporter.Configure(questPdfLicenseName);
}

// Official report print template branding (header logo, entity names).
var brandingSection = builder.Configuration.GetSection("ReportBranding");
var brandingLogoPath = brandingSection["LogoPath"];
var brandingLogoAbsolute = string.IsNullOrWhiteSpace(brandingLogoPath)
    ? null
    : Path.Combine(builder.Environment.ContentRootPath, brandingLogoPath);

var republicHeaderPath = brandingSection["RepublicHeaderPath"];
var republicHeaderAbsolute = string.IsNullOrWhiteSpace(republicHeaderPath)
    ? null
    : Path.Combine(builder.Environment.ContentRootPath, republicHeaderPath);

var ministryHeaderPath = brandingSection["MinistryHeaderPath"];
var ministryHeaderAbsolute = string.IsNullOrWhiteSpace(ministryHeaderPath)
    ? null
    : Path.Combine(builder.Environment.ContentRootPath, ministryHeaderPath);

ERP_Government.Infrastructure.Services.ReportBranding.Configure(
    brandingSection["GovernmentLine"] ?? "الجمهورية اليمنية",
    brandingSection["OrganizationName"] ?? string.Empty,
    brandingSection["DepartmentName"],
    brandingLogoAbsolute,
    republicHeaderAbsolute,
    ministryHeaderAbsolute);

builder.Services.AddSingleton<AuthorizationStartupValidator>();

var app = builder.Build();
app.Logger.LogInformation(
    "Startup diagnostic: WebApplication built at {ElapsedMilliseconds}ms",
    startupStopwatch.ElapsedMilliseconds);

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    // Finish migration + seeding before hosted services or HTTP traffic can
    // query the schema. With a persistent SQL container this is heavy only on
    // the first run; SeedAsync skips the full seed once users already exist.
    app.Logger.LogInformation(
        "Startup diagnostic: database initialization starting at {ElapsedMilliseconds}ms",
        startupStopwatch.ElapsedMilliseconds);
    await app.InitialiseDatabaseAsync();
    app.Logger.LogInformation(
        "Startup diagnostic: database initialization finished at {ElapsedMilliseconds}ms",
        startupStopwatch.ElapsedMilliseconds);
}
else
{
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseCors(static builder => 
    builder.AllowAnyMethod()
        .AllowAnyHeader()
        .AllowAnyOrigin());

app.UseExceptionHandler(options => { });

app.UseAuthentication();
app.UseAuthorization();

app.UseMiddleware<ERP_Government.Web.Middleware.RecordSessionOnLoginMiddleware>();

app.UseFileServer();

app.MapOpenApi();
app.MapScalarApiReference();


app.Logger.LogInformation(
    "Startup diagnostic: endpoint mapping starting at {ElapsedMilliseconds}ms",
    startupStopwatch.ElapsedMilliseconds);
app.MapDefaultEndpoints();
app.MapEndpoints(typeof(Program).Assembly);
app.Logger.LogInformation(
    "Startup diagnostic: endpoint mapping finished at {ElapsedMilliseconds}ms",
    startupStopwatch.ElapsedMilliseconds);

// Validate authorization coverage at startup
var authValidator = app.Services.GetRequiredService<AuthorizationStartupValidator>();
app.Logger.LogInformation(
    "Startup diagnostic: authorization validation starting at {ElapsedMilliseconds}ms",
    startupStopwatch.ElapsedMilliseconds);
authValidator.Validate(app);
app.Logger.LogInformation(
    "Startup diagnostic: authorization validation finished at {ElapsedMilliseconds}ms",
    startupStopwatch.ElapsedMilliseconds);

app.MapFallback("/api/{**path}", () => Results.NotFound());
app.MapFallbackToFile("index.html");

app.Lifetime.ApplicationStarted.Register(() =>
{
    app.Logger.LogInformation(
        "Startup diagnostic: host started and listening at {ElapsedMilliseconds}ms",
        startupStopwatch.ElapsedMilliseconds);
});
app.Logger.LogInformation(
    "Startup diagnostic: calling app.Run at {ElapsedMilliseconds}ms",
    startupStopwatch.ElapsedMilliseconds);

app.Run();
