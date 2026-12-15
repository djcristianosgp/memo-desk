using System.IO;
using System.IO.Pipes;
using System.Text;

namespace MemoDesk.App.Services;

public sealed class SingleInstanceService : IDisposable
{
    private const string MutexName = @"Local\MemoDesk_SingleInstance_Mutex_v1";
    private const string PipeName = "MemoDesk_Activation_Pipe_v1";
    private Mutex? _mutex;
    private CancellationTokenSource? _cts;

    public bool TryAcquirePrimary()
    {
        _mutex = new Mutex(true, MutexName, out var createdNew);
        return createdNew;
    }

    public static void SignalExistingInstance(string command = "SHOW_CENTRAL")
    {
        try
        {
            using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
            client.Connect(1500);
            var bytes = Encoding.UTF8.GetBytes(command);
            client.Write(bytes, 0, bytes.Length);
        }
        catch
        {
            // Ignore if pipe not ready
        }
    }

    public void StartListening(Action<string> onCommand)
    {
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        _ = Task.Run(async () =>
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    await using var server = new NamedPipeServerStream(PipeName, PipeDirection.In);
                    await server.WaitForConnectionAsync(token);
                    using var reader = new StreamReader(server, Encoding.UTF8);
                    var cmd = await reader.ReadToEndAsync(token);
                    if (!string.IsNullOrWhiteSpace(cmd))
                        onCommand(cmd.Trim());
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch
                {
                    await Task.Delay(250, token);
                }
            }
        }, token);
    }

    public void Dispose()
    {
        _cts?.Cancel();
        _cts?.Dispose();
        try { _mutex?.ReleaseMutex(); } catch { }
        _mutex?.Dispose();
    }
}
