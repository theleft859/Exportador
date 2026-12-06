using System.Diagnostics;
using System.Text;

namespace Skaphe.Exporter.Worker;

public sealed class ProcessRunner
{
    public async Task<(int ExitCode, string Stdout, string Stderr)> RunAsync(string executable, IEnumerable<string> args, CancellationToken ct)
    {
        var resolvedExecutable = ResolveExecutable(executable);
        var psi = new ProcessStartInfo(resolvedExecutable)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = new UTF8Encoding(false),
            StandardErrorEncoding = new UTF8Encoding(false),
            CreateNoWindow = true
        };
        foreach (var a in args) psi.ArgumentList.Add(a);

        try
        {
            using var p = new Process { StartInfo = psi };
            p.Start();
            using var registration = ct.Register(() => { try { if (!p.HasExited) p.Kill(entireProcessTree: true); } catch (InvalidOperationException) { } });
            var stdoutTask = p.StandardOutput.ReadToEndAsync(ct);
            var stderrTask = p.StandardError.ReadToEndAsync(ct);
            await p.WaitForExitAsync(ct);
            return (p.ExitCode, await stdoutTask, await stderrTask);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"No fue posible ejecutar '{resolvedExecutable}'. Verifique que la herramienta esté incluida/configurada. {ex.Message}", ex);
        }
    }

    private static string ResolveExecutable(string executable)
    {
        if (Path.IsPathRooted(executable) || !executable.Contains(Path.DirectorySeparatorChar) && !executable.Contains(Path.AltDirectorySeparatorChar))
            return executable;
        return Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, executable));
    }
}
