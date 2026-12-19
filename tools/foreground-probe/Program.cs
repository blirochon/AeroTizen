using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Tizen.Applications;

internal sealed class ForegroundProbe : ServiceApplication
{
    private const int Port = 47791;
    private const int LifetimeSeconds = 120;
    private const int RequestTimeoutSeconds = 3;
    private const int MaxContexts = 256;
    private const int MaxRequestBytes = 2048;
    private readonly CancellationTokenSource lifetime = new(TimeSpan.FromSeconds(LifetimeSeconds));
    private TcpListener? listener;

    public static void Main(string[] args)
    {
        using var probe = new ForegroundProbe();
        probe.Run(args);
    }

    protected override void OnCreate()
    {
        base.OnCreate();
        _ = Task.Run(ServeAsync);
    }

    protected override void OnTerminate()
    {
        lifetime.Cancel();
        listener?.Stop();
        base.OnTerminate();
    }

    private async Task ServeAsync()
    {
        try
        {
            listener = new TcpListener(IPAddress.Loopback, Port);
            listener.Start(1);
            while (!lifetime.IsCancellationRequested)
            {
                using TcpClient client = await listener.AcceptTcpClientAsync(lifetime.Token);
                using var requestTimeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                requestTimeout.CancelAfter(TimeSpan.FromSeconds(RequestTimeoutSeconds));
                try
                {
                    await ReplyAsync(client, requestTimeout.Token);
                }
                catch (Exception error) when (error is OperationCanceledException or System.IO.IOException or SocketException)
                {
                    // A client disconnect or timeout must not stop the probe.
                }
            }
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (SocketException) { }
        finally
        {
            listener?.Stop();
            Exit();
        }
    }

    private static async Task ReplyAsync(TcpClient client, CancellationToken token)
    {
        using NetworkStream stream = client.GetStream();
        var request = new byte[MaxRequestBytes];
        int received = 0;
        while (received < request.Length)
        {
            int read = await stream.ReadAsync(request.AsMemory(received), token);
            if (read == 0) return;
            received += read;
            string header = Encoding.ASCII.GetString(request, 0, received);
            if (!header.Contains("\r\n\r\n", StringComparison.Ordinal)) continue;
            bool valid = header.StartsWith("GET /states HTTP/1.", StringComparison.Ordinal);
            object payload = valid ? await ReadStatesAsync(token) : new { error = "not_found" };
            byte[] body = JsonSerializer.SerializeToUtf8Bytes(payload);
            byte[] response = Encoding.ASCII.GetBytes(
                $"HTTP/1.1 {(valid ? "200 OK" : "404 Not Found")}\r\nContent-Type: application/json\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n");
            await stream.WriteAsync(response, token);
            await stream.WriteAsync(body, token);
            return;
        }
    }

    private static async Task<object> ReadStatesAsync(CancellationToken token)
    {
        var states = new SortedDictionary<string, string>(StringComparer.Ordinal);
        int failed = 0;
        bool truncated = false;
        try
        {
            var contexts = await ApplicationManager.GetRunningApplicationsAsync().WaitAsync(token);
            int inspected = 0;
            foreach (var context in contexts)
            {
                using (context)
                {
                    if (inspected++ >= MaxContexts)
                    {
                        truncated = true;
                        continue;
                    }
                    try
                    {
                        states[context.ApplicationId] = context.State.ToString();
                    }
                    catch (Exception)
                    {
                        failed++;
                    }
                }
            }
            return new
            {
                schema_version = 1,
                at = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                status = failed == 0 && !truncated ? "ok" : "partial",
                failed,
                truncated,
                states,
                foreground = states.Where(item => item.Value == "Foreground").Select(item => item.Key).ToArray()
            };
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception error)
        {
            return new { schema_version = 1, status = "unavailable", error = error.GetType().Name };
        }
    }
}
