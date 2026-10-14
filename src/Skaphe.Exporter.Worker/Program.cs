using Skaphe.Exporter.Worker;

var builder = Host.CreateApplicationBuilder(args);
if (builder.Environment.IsDevelopment()) builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true);
builder.Configuration.AddEnvironmentVariables().AddCommandLine(args);
if ((builder.Configuration["Api:WorkerKey"]?.Length ?? 0) < 32)
    throw new InvalidOperationException("Configure Api:WorkerKey with at least 32 characters in a secret source.");
if (!builder.Environment.IsDevelopment() && (string.IsNullOrWhiteSpace(builder.Configuration["Agent:Id"]) || !Uri.TryCreate(builder.Configuration["Api:BaseUrl"], UriKind.Absolute, out var apiUri) || (apiUri.Scheme != "https" && !builder.Configuration.GetValue<bool>("Api:AllowInsecureHttp"))))
    throw new InvalidOperationException("Production requires Agent:Id and an HTTPS API endpoint.");
builder.Services.AddWindowsService(options => options.ServiceName = "Skaphe Document Export Worker");
builder.Services.AddHttpClient<ExporterApiClient>();
builder.Services.AddSingleton<ResourceMonitor>();
builder.Services.AddSingleton<ProcessRunner>();
builder.Services.AddSingleton<PdfProcessor>();
builder.Services.AddHostedService<WorkerService>();
await builder.Build().RunAsync();
