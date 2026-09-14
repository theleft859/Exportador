using System.Diagnostics;
using System.Text;

namespace Skaphe.Exporter.Worker;

public sealed class ProcessRunner
{
    public async Task<(int ExitCode, string Stdout, string Stderr)> RunAsync(string executable, IEnumerable<string> args, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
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
            throw new InvalidOperationException($"No fue posible ejecutar '{executable}'. Verifique que la herramienta esté instalada/configurada. {ex.Message}", ex);
        }
    }
}
