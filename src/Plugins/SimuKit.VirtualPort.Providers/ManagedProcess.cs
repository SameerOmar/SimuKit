// -----------------------------------------------------------------------
//  <copyright file="ManagedProcess.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Diagnostics;
using System.Text;

namespace SimuKit.VirtualPort.Providers;

internal sealed record ProcessResult(int ExitCode, string StandardOutput, string StandardError);

/// <summary>Runs a trusted executable directly with argument-list escaping and bounded captured output.</summary>
internal static class ManagedProcess
{
    private const int MaximumCapturedCharacters = 32_768;

    public static async Task<ProcessResult> RunAsync(string executablePath, IReadOnlyList<string> arguments, int timeoutMilliseconds, CancellationToken cancellationToken)
    {
        ManagedChildProcess child = Start(executablePath, arguments);
        try
        {
            using CancellationTokenSource timeout = new CancellationTokenSource(timeoutMilliseconds);
            using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
            try
            {
                await child.WaitForExitAsync(linked.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                await child.KillAsync().ConfigureAwait(false);
                if (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }

                throw new TimeoutException($"External process exceeded the configured {timeoutMilliseconds} ms operation timeout.");
            }

            return await child.GetResultAsync().ConfigureAwait(false);
        }
        finally { await child.DisposeAsync().ConfigureAwait(false); }
    }

    public static ManagedChildProcess Start(string executablePath, IReadOnlyList<string> arguments)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executablePath);
        if (!Path.IsPathFullyQualified(executablePath) || !File.Exists(executablePath))
        {
            throw new FileNotFoundException("Configured provider executable does not exist at the trusted absolute path.", executablePath);
        }

        ProcessStartInfo startInfo = new ProcessStartInfo
        {
            FileName = executablePath,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        foreach (string argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        Process process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
        if (!process.Start())
        {
            process.Dispose();
            throw new InvalidOperationException("Configured provider process did not start.");
        }

        return new ManagedChildProcess(process, MaximumCapturedCharacters);
    }
}

internal sealed class ManagedChildProcess : IAsyncDisposable
{
    private readonly Process _process;
    private readonly BoundedOutput _stdout;
    private readonly BoundedOutput _stderr;
    private readonly Task _stdoutPump;
    private readonly Task _stderrPump;
    private int _disposed;

    internal ManagedChildProcess(Process process, int outputBound)
    {
        _process = process;
        _stdout = new BoundedOutput(outputBound);
        _stderr = new BoundedOutput(outputBound);
        _stdoutPump = PumpAsync(process.StandardOutput, _stdout);
        _stderrPump = PumpAsync(process.StandardError, _stderr);
    }

    public bool HasExited => _process.HasExited;
    public Task WaitForExitAsync(CancellationToken cancellationToken)
    {
        return _process.WaitForExitAsync(cancellationToken);
    }

    public async Task<ProcessResult> GetResultAsync()
    {
        await _process.WaitForExitAsync().ConfigureAwait(false);
        await Task.WhenAll(_stdoutPump, _stderrPump).ConfigureAwait(false);
        return new ProcessResult(_process.ExitCode, _stdout.ToString(), _stderr.ToString());
    }

    public async Task KillAsync()
    {
        try
        {
            if (!_process.HasExited)
            {
                _process.Kill(entireProcessTree: true);
            }
        }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception) { }

        try
        {
            await _process.WaitForExitAsync().ConfigureAwait(false);
        }
        catch (InvalidOperationException) { }

        await Task.WhenAll(_stdoutPump, _stderrPump).ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        if (!_process.HasExited)
        {
            await KillAsync().ConfigureAwait(false);
        }

        _process.Dispose();
    }

    private static async Task PumpAsync(StreamReader reader, BoundedOutput output)
    {
        char[] buffer = new char[2048];
        while (true)
        {
            int read = await reader.ReadAsync(buffer.AsMemory()).ConfigureAwait(false);
            if (read == 0)
            {
                return;
            }

            output.Append(buffer.AsSpan(0, read));
        }
    }

    private sealed class BoundedOutput(int maximumCharacters)
    {
        private readonly StringBuilder _builder = new();
        private readonly object _gate = new();
        private bool _truncated;
        public void Append(ReadOnlySpan<char> value)
        {
            lock (_gate)
            {
                int remaining = maximumCharacters - _builder.Length;
                if (remaining > 0)
                {
                    _builder.Append(value[..Math.Min(remaining, value.Length)]);
                }

                if (value.Length > remaining)
                {
                    _truncated = true;
                }
            }
        }
        public override string ToString()
        {
            lock (_gate)
            {
                return _truncated ? _builder + " [output truncated]" : _builder.ToString();
            }
        }
    }
}
