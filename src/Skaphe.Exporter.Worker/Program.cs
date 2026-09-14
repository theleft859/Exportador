using Skaphe.Exporter.Worker;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddWindowsService(options => options.ServiceName = "Skaphe Document Export Worker");
builder.Services.AddHttpClient<ExporterApiClient>();
builder.Services.AddSingleton<ResourceMonitor>();
builder.Services.AddSingleton<ProcessRunner>();
builder.Services.AddSingleton<PdfProcessor>();
builder.Services.AddHostedService<WorkerService>();
await builder.Build().RunAsync();
