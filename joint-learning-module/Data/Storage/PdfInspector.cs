using System.ComponentModel;
using System.Diagnostics;
using Application.Interfaces.Storage;
using Models.Entities;
using Models.Enums;

namespace Data.Storage;

public sealed class PdfInspector(IPdfStore store, string executable) : IPdfInspector
{
    public async Task<ArtifactState> InspectAsync(Artifact artifact, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        try
        {
            await using var stream = await store.OpenVerifiedAsync(artifact, timeout.Token);
            var readable = await RenderAsync(stream, timeout.Token);
            return readable ? ArtifactState.Ready : ArtifactState.Quarantined;
        }
        catch (InvalidDataException)
        {
            return ArtifactState.Quarantined;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return ArtifactState.Failed;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or Win32Exception)
        {
            return ArtifactState.Failed;
        }
    }

    private async Task<bool> RenderAsync(Stream pdf, CancellationToken ct)
    {
        // Render every page to a tiny grayscale image on stdout. No user-controlled path or arguments.
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo(executable)
            {
                ArgumentList = { "-scale-to", "1", "-gray", "-" },
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            }
        };
        process.Start();
        try
        {
            var output = DrainAsync(process.StandardOutput.BaseStream, ct);
            var errors = DrainAsync(process.StandardError.BaseStream, ct);
            await using (var input = process.StandardInput.BaseStream)
                await pdf.CopyToAsync(input, ct);
            await process.WaitForExitAsync(ct);
            await Task.WhenAll(output, errors);

            return process.ExitCode == 0 && await output && !await errors;
        }
        finally
        {
            if (!process.HasExited)
                process.Kill();
        }
    }

    private static async Task<bool> DrainAsync(Stream stream, CancellationToken ct)
    {
        var buffer = new byte[4096];
        var hasData = false;
        while (await stream.ReadAsync(buffer, ct) > 0)
            hasData = true;
        return hasData;
    }
}
