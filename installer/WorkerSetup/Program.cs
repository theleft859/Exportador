using System.Diagnostics;
using System.Text.Json;

if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Este instalador solo funciona en Windows.");
using var mutex = new Mutex(true, "Global\\SkapheDocumentExporterWorkerSetup", out var owner);
if (!owner) throw new InvalidOperationException("El instalador ya está ejecutándose.");

var root = AppContext.BaseDirectory;
var settingsPath = Path.Combine(root, "worker-settings.json");
var settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(settingsPath), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
    ?? throw new InvalidOperationException("Configuración inválida.");
if (string.IsNullOrWhiteSpace(settings.ApiBaseUrl) || string.IsNullOrWhiteSpace(settings.WorkerKey))
    throw new InvalidOperationException("ApiBaseUrl y WorkerKey son obligatorios.");

var installDir = settings.InstallDirectory ?? @"C:\SkapheExporter\Worker";
Directory.CreateDirectory(installDir);
var payload = Path.Combine(root, "worker-payload");
if (!Directory.Exists(payload)) throw new DirectoryNotFoundException("No se encontró worker-payload junto al instalador.");
CopyDirectory(payload, installDir);

var ocrSetup = Path.Combine(root, "setup-ocr.ps1");
if (File.Exists(ocrSetup))
    Run("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -File \"{ocrSetup}\" -WorkerDirectory \"{installDir}\"");

var toolsRoot = Path.Combine(installDir, "tools");
var toolEnvironment = new Dictionary<string, string?>
{
    ["Tools__OcrMyPdf"] = Path.Combine(toolsRoot, "ocrmypdf", "venv", "Scripts", "ocrmypdf.exe"),
    ["Tools__PdfToText"] = Path.Combine(toolsRoot, "pdftotext", "pdftotext.exe"),
    ["Tools__Ghostscript"] = Path.Combine(toolsRoot, "ghostscript", "bin", "gswin64c.exe"),
    ["Tools__ExifTool"] = Path.Combine(toolsRoot, "exiftool", "exiftool.exe"),
    ["Tools__VeraPdf"] = Path.Combine(toolsRoot, "verapdf-runtime", "verapdf-portable.bat"),
    ["Tools__Tesseract"] = Path.Combine(toolsRoot, "tesseract", "tesseract.exe"),
    ["Tools__PdfADefinitionFile"] = Path.Combine(toolsRoot, "pdfa", "PDFA_def.ps"),
    ["Tools__IccProfile"] = Path.Combine(toolsRoot, "pdfa", "srgb.icc")
};
foreach (var item in toolEnvironment) Environment.SetEnvironmentVariable(item.Key, item.Value, EnvironmentVariableTarget.Machine);

var env = new Dictionary<string,string?> {
    ["Api__BaseUrl"] = settings.ApiBaseUrl, ["Api__WorkerKey"] = settings.WorkerKey,
    ["Api__AllowInsecureHttp"] = settings.AllowInsecureHttp ? "true" : "false",
    ["Agent__Id"] = string.IsNullOrWhiteSpace(settings.AgentId) ? Environment.MachineName : settings.AgentId, ["Agent__Platform"] = "Windows", ["Agent__Version"] = settings.Version,
    ["Agent__MaxConcurrentJobs"] = settings.MaxConcurrentJobs.ToString(), ["Agent__DataDirectory"] = settings.DataDirectory
};
foreach (var item in env) Environment.SetEnvironmentVariable(item.Key, item.Value, EnvironmentVariableTarget.Machine);

var exe = Path.Combine(installDir, "Skaphe.Exporter.Worker.exe");
Run("sc.exe", $"stop {settings.ServiceName}", false);
Run("sc.exe", $"delete {settings.ServiceName}", false);
Run("sc.exe", $"create {settings.ServiceName} binPath= \"{exe}\" start= auto DisplayName= \"Skaphe Document Export Worker\"");
Run("sc.exe", $"description {settings.ServiceName} \"Agente distribuido para procesamiento documental Skaphe.\"");
Run("sc.exe", $"failure {settings.ServiceName} reset= 86400 actions= restart/5000/restart/15000/restart/30000");
if (!string.IsNullOrWhiteSpace(settings.ServiceAccount))
{
    if (string.IsNullOrWhiteSpace(settings.ServicePassword) || settings.ServicePassword.StartsWith("REEMPLAZAR", StringComparison.OrdinalIgnoreCase))
        throw new InvalidOperationException("ServicePassword es obligatorio cuando se configura ServiceAccount.");
    Run("sc.exe", $"config {settings.ServiceName} obj= \"{settings.ServiceAccount}\" password= \"{settings.ServicePassword}\"");
}
Run("sc.exe", $"start {settings.ServiceName}");
Console.WriteLine($"Worker instalado correctamente en {installDir}.");

static void Run(string file, string args, bool required = true) { using var p = Process.Start(new ProcessStartInfo(file,args){UseShellExecute=false}); p!.WaitForExit(); if(required && p.ExitCode != 0) throw new InvalidOperationException($"Falló {file} {args} ({p.ExitCode})."); }
static void CopyDirectory(string source, string target) { foreach (var d in Directory.GetDirectories(source,"*",SearchOption.AllDirectories)) Directory.CreateDirectory(Path.Combine(target,Path.GetRelativePath(source,d))); foreach (var f in Directory.GetFiles(source,"*",SearchOption.AllDirectories)) File.Copy(f,Path.Combine(target,Path.GetRelativePath(source,f)),true); }
record Settings(string ApiBaseUrl, string WorkerKey, string? AgentId = null, int MaxConcurrentJobs = 5, string Version = "1.0.14", string ServiceName = "SkapheDocumentExportWorker", string? InstallDirectory = null, string? DataDirectory = null, bool AllowInsecureHttp = false, string? ServiceAccount = null, string? ServicePassword = null);
