using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Full.NET.IntegrationTests.Api;

namespace Full.NET.IntegrationTests.Data;

public sealed partial class AdditionalDatabaseCommitReplyTests
{
    private sealed partial class PostgreSqlHosts
    {
        // 仅真实浏览器验收需要 Node、Vite 和 Playwright，常规数据库分片仍可独立执行。
        private static string? VueMode => Environment.GetEnvironmentVariable("FULLNET_TEST_POSTGRES_HA_VUE");
        private static bool VerifyVue => VueMode == "1" || VerifyOidc;
        private static bool LoseTicketReply => VueMode is "oidc-ack-loss" or "oidc-published-ack-loss";
        private static bool PublishedRotation => VueMode is "oidc-published-rotation" or "oidc-published-ack-loss";
        private static bool UsePublishedOidc => VueMode == "oidc-published" || PublishedRotation;
        private bool Rotate => _rotation is not null || PublishedRotation;
        private static bool VerifyOidc => VueMode is "oidc-center" or "oidc-rotation" || LoseTicketReply || UsePublishedOidc;
        private Process? _vue;
        private Task<string>? _browserErrors;

        private static string BrowserOrigin()
        {
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            return $"{(VerifyOidc ? "https" : "http")}://localhost:{((IPEndPoint)listener.LocalEndpoint).Port}";
        }

        private async Task StartVueAsync(string origin, HostTestIdentity user, CancellationToken token)
        {
            var start = new ProcessStartInfo("node")
            {
                WorkingDirectory = FullNetApiFactory.FindRepositoryRoot(),
                ArgumentList = { "tests/e2e/admin-real-stack/scripts/postgresql-failover.mjs" },
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardInputEncoding = new UTF8Encoding(false), StandardErrorEncoding = Encoding.UTF8,
                StandardOutputEncoding = Encoding.UTF8
            };
            var api = _oidcRoot is null ? _apiProcess.BaseAddress : ConfigureOidcBrowser(start);
            _vue = Process.Start(start) ?? throw new InvalidOperationException("无法启动 Vue 故障切换测试。");
            _browserErrors = _vue.StandardError.ReadToEndAsync(token);
            // 仅通过匿名管道传递测试凭据，等待页面成功读取真实工作台后才允许停主。
            await _vue.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new
            {
                origin, api, oidc = VerifyOidc, rotate = Rotate, lostReply = LoseTicketReply,
                username = user.Username,
                password = FullNetApiFactory.TestPassword, id = user.UserId
            }));
            await ExpectVueAsync("ready", token);
            if (_oidcRoot is not null) _initialTicket = await ReadBrowserTicketAsync(original, token);
            if (UsePublishedOidc)
            {
                _publishedRefresh = await ReadRefreshIdsAsync(original, token);
                Assert.AreEqual(Guid.Empty, _publishedRefresh.Redeemed);
            }
        }

        private async Task ExpectVueAsync(string stage, CancellationToken token)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(90));
            var line = await _vue!.StandardOutput.ReadLineAsync(timeout.Token);
            if (line is null) Assert.Fail($"Vue 未完成 {stage}。{await _browserErrors!.WaitAsync(timeout.Token)}");
            Assert.AreEqual(stage, line);
        }

        private async Task AssertVueRecoveredAsync(string leader, CancellationToken token)
        {
            await ExpectVueAsync("unavailable", token);
            if (UsePublishedOidc && !PublishedRotation) await RestartPublishedOidcAsync(token);
            var expired = Rotate && !LoseTicketReply;
            if (expired) await WaitForLeaseExpiryAsync(leader, token);
            await _vue!.StandardInput.WriteLineAsync("recovered");
            await ExpectVueAsync(expired ? "rejected" : "restored", token);
            await _vue.WaitForExitAsync(token);
            var report = await _browserErrors!;
            Assert.AreEqual(0, _vue.ExitCode, report);
            Console.WriteLine(report);
        }

        private async Task StopVueAsync()
        {
            if (_vue is null) return;
            using (_vue)
            {
                _vue.StandardInput.Close();
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                try { await _vue.WaitForExitAsync(timeout.Token); }
                catch (OperationCanceledException) when (!_vue.HasExited)
                {
                    _vue.Kill(entireProcessTree: true);
                    await _vue.WaitForExitAsync();
                }
            }
        }
    }
}
