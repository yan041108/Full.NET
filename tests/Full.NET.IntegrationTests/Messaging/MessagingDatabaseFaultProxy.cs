using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;

namespace Full.NET.IntegrationTests.Messaging;

/// <summary>仅转发独享测试数据库的原始双向字节；断连时关闭已建立连接与新连接，不改写数据库协议。</summary>
internal sealed class MessagingDatabaseFaultProxy : IAsyncDisposable
{
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _stop = new();
    private readonly ConcurrentDictionary<TcpClient, byte> _clients = new();
    private readonly ConcurrentBag<Task> _connections = [];
    private readonly Task _accept;
    private readonly int _upstreamPort;
    private readonly ResponseGate? _responseGate;
    private readonly RequestGate? _requestGate;
    private volatile bool _disconnected;
    internal int Port { get; }

    internal MessagingDatabaseFaultProxy(int upstreamPort, bool dockerReachable = false,
        ResponseGate? responseGate = null, RequestGate? requestGate = null)
    {
        _upstreamPort = upstreamPort;
        _responseGate = responseGate;
        _requestGate = requestGate;
        _listener = new(dockerReachable ? IPAddress.Any : IPAddress.Loopback, 0);
        _listener.Start(); Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _accept = AcceptAsync();
    }

    internal void SetDisconnected(bool disconnected)
    {
        _disconnected = disconnected;
        if (disconnected) foreach (var client in _clients.Keys) client.Dispose();
    }

    private async Task AcceptAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                var client = await _listener.AcceptTcpClientAsync(_stop.Token);
                if (_disconnected) { client.Dispose(); continue; }
                _connections.Add(ForwardAsync(client));
            }
            catch (OperationCanceledException) when (_stop.IsCancellationRequested) { break; }
        }
    }

    private async Task ForwardAsync(TcpClient downstream)
    {
        using (downstream)
        using (var upstream = new TcpClient())
        using (var lifetime = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token))
        {
            _clients[downstream] = 0;
            try
            {
                await upstream.ConnectAsync(IPAddress.Loopback, _upstreamPort, lifetime.Token);
                var request = _requestGate is null
                    ? downstream.GetStream().CopyToAsync(upstream.GetStream(), lifetime.Token)
                    : _requestGate.ForwardAsync(downstream.GetStream(), upstream.GetStream(), lifetime.Token);
                var response = _responseGate is null
                    ? upstream.GetStream().CopyToAsync(downstream.GetStream(), lifetime.Token)
                    : _responseGate.ForwardAsync(upstream.GetStream(), downstream.GetStream(), lifetime.Token);
                await Task.WhenAny(request, response);
                lifetime.Cancel(); upstream.Dispose(); downstream.Dispose();
                try { await Task.WhenAll(request, response); }
                catch (Exception error) when (error is IOException or SocketException or OperationCanceledException or ObjectDisposedException) { }
            }
            catch (Exception error) when (error is IOException or SocketException or OperationCanceledException or ObjectDisposedException) { }
            finally { _clients.TryRemove(downstream, out _); }
        }
    }

    /// <summary>在独享测试连接中暂停转发请求，保留已建立的 TCP 连接，模拟链路无响应。</summary>
    internal sealed class RequestGate
    {
        private readonly TaskCompletionSource _held = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _resume = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private volatile bool _paused;

        internal Task Held => _held.Task;
        internal void Pause() => _paused = true;
        internal void Resume() => _resume.TrySetResult();

        internal async Task ForwardAsync(Stream source, Stream target, CancellationToken token)
        {
            var buffer = new byte[8192];
            while (true)
            {
                var count = await source.ReadAsync(buffer, token);
                if (count == 0) return;
                if (_paused && !_resume.Task.IsCompleted)
                {
                    _held.TrySetResult();
                    await _resume.Task.WaitAsync(token);
                }
                await target.WriteAsync(buffer.AsMemory(0, count), token);
            }
        }
    }

    /// <summary>独占连接的单次应答拦截。启用前正常转发，之后只允许请求到达数据库。</summary>
    internal sealed class ResponseGate
    {
        private readonly TaskCompletionSource _held = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _drop = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _armed;

        internal void Arm() => Interlocked.Exchange(ref _armed, 1);
        internal Task Held => _held.Task;
        internal void DropHeldConnection() => _drop.TrySetResult();

        internal async Task ForwardAsync(Stream source, Stream target, CancellationToken token)
        {
            var buffer = new byte[8192];
            while (true)
            {
                var count = await source.ReadAsync(buffer, token);
                if (count == 0) return;
                // 必须在读取之后判断，避免放行启用拦截前已经挂起的下一次读取。
                if (Interlocked.Exchange(ref _armed, 0) == 1)
                {
                    _held.TrySetResult();
                    await _drop.Task.WaitAsync(token);
                    return;
                }
                await target.WriteAsync(buffer.AsMemory(0, count), token);
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        _stop.Cancel(); _listener.Stop();
        foreach (var client in _clients.Keys) client.Dispose();
        await _accept; await Task.WhenAll(_connections); _stop.Dispose();
    }
}
