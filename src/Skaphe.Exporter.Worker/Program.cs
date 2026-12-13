using Skaphe.Exporter.Worker;

var builder = Host.CreateApplicationBuilder(args);
if (builder.Environment.IsDevelopment()) builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true);
builder.Configuration.AddEnvironmentVariables().AddCommandLine(args);
ConfigureBundledToolEnvironment(builder.Configuration);
if ((builder.Configuration["Api:WorkerKey"]?.Length ?? 0) < 32)
    throw new InvalidOperationException("Configure Api:WorkerKey with at least 32 characters in a secret source.");
if (!builder.Environment.IsDevelopment() && (!Uri.TryCreate(builder.Configuration["Api:BaseUrl"], UriKind.Absolute, out var apiUri) || (apiUri.Scheme != "https" && !builder.Configuration.GetValue<bool>("Api:AllowInsecureHttp"))))
    throw new InvalidOperationException("Production requires an HTTPS API endpoint.");
builder.Services.AddWindowsService(options => options.ServiceName = "Skaphe Document Export Worker");
builder.Services.AddHttpClient<ExporterApiClient>();
builder.Services.AddHttpClient<MeilisearchClient>();
builder.Services.AddHttpClient<ExternalPdfService>(client => client.Timeout = TimeSpan.FromSeconds(builder.Configuration.GetValue("ExternalPdfService:TimeoutSeconds", 120)));
builder.Services.AddSingleton<ResourceMonitor>();
builder.Services.AddSingleton<ProcessRunner>();
builder.Services.AddSingleton<ToolingValidator>();
builder.Services.AddSingleton<PackageBuilder>();
builder.Services.AddSingleton<PdfProcessor>();
builder.Services.AddSingleton<OcrIndexer>();
builder.Services.AddHostedService<WorkerService>();
using (var startupProvider = builder.Services.BuildServiceProvider())
    startupProvider.GetRequiredService<ToolingValidator>().Validate();
await builder.Build().RunAsync();

static void ConfigureBundledToolEnvironment(IConfiguration cfg)
{
    var configuredRoot = cfg["Tools:Root"];
    if (string.IsNullOrWhiteSpace(configuredRoot)) return;
    var root = Path.IsPathRooted(configuredRoot) ? configuredRoot : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, configuredRoot));
    var tesseract = Path.Combine(root, "tesseract");
    var tessdata = Path.Combine(tesseract, "tessdata");
    var ghostscript = Path.Combine(root, "ghostscript", "bin");
    if (Directory.Exists(tessdata)) Environment.SetEnvironmentVariable("TESSDATA_PREFIX", tessdata);
    var paths = new[] { tesseract, ghostscript }.Where(Directory.Exists).ToArray();
    if (paths.Length > 0)
        Environment.SetEnvironmentVariable("PATH", string.Join(Path.PathSeparator, paths.Append(Environment.GetEnvironmentVariable("PATH") ?? "")));
}
