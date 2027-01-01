using Full.NET.Hosting.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Full.NET.Modules.Notifications.Providers.DingTalk;

/// <summary>通过钉钉开放平台调用 gettoken 与 createAndDeliver。</summary>
internal sealed class HttpDingTalkTransport(IHttpClientFactory httpClientFactory) : IDingTalkTransport
{
    public const string HttpClientName = "Notifications.DingTalk";
    internal const string LookupHttpClientName = "Notifications.DingTalk.Lookup";

    private const string TokenEndpoint = "https://oapi.dingtalk.com/gettoken";
    private const string CreateAndDeliverEndpoint =
        "https://api.dingtalk.com/v1.0/card/instances/createAndDeliver";

    public async ValueTask<DingTalkAccessToken> GetAccessTokenAsync(
        string appKey,
        string appSecret,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var client = httpClientFactory.CreateClient(LookupHttpClientName);
        var url =
            $"{TokenEndpoint}?appkey={Uri.EscapeDataString(appKey)}&appsecret={Uri.EscapeDataString(appSecret)}";
        HttpResponseMessage response;
        try
        {
            response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (HttpRequestException)
        {
            throw new DingTalkTransportException(
                DingTalkTransportFailureKind.Transient,
                "The DingTalk token endpoint could not be reached.");
        }

        using (response)
        {
            var body = await BoundedHttpContent.ReadAsStringAsync(response.Content, 2 * 1024 * 1024, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw new DingTalkTransportException(
                    ClassifyHttpStatus(response.StatusCode),
                    "The DingTalk token endpoint returned an error response.");
            }

            return ParseAccessToken(body);
        }
    }

    public async ValueTask<string> CreateAndDeliverAsync(
        string accessToken,
        DingTalkCreateAndDeliverCommand command,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var payload = BuildPayload(command);
        var client = httpClientFactory.CreateClient(HttpClientName);
        using var request = new HttpRequestMessage(HttpMethod.Post, CreateAndDeliverEndpoint)
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("x-acs-dingtalk-access-token", accessToken);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        HttpResponseMessage response;
        try
        {
            response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (HttpRequestException)
        {
            throw new DingTalkTransportException(
                DingTalkTransportFailureKind.Unknown,
                "The DingTalk card endpoint could not be reached.");
        }

        using (response)
        {
            var body = await BoundedHttpContent.ReadAsStringAsync(response.Content, 2 * 1024 * 1024, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw new DingTalkTransportException(
                    response.StatusCode >= System.Net.HttpStatusCode.InternalServerError
                        ? DingTalkTransportFailureKind.Unknown : ClassifyHttpStatus(response.StatusCode),
                    "The DingTalk card endpoint returned an error response.");
            }

            return ParseCreateAndDeliverResponse(body, command);
        }
    }

    /// <summary>创建钉钉审批实例并解析提供程序应答。</summary>
    /// <param name="accessToken">提供程序授权令牌。</param>
    /// <param name="command">已经编译和校验的外部调用参数。</param>
    /// <param name="cancellationToken">取消当前操作的令牌。</param>
    public async ValueTask<string> CreateProcessInstanceAsync(
        string accessToken,
        DingTalkCreateProcessInstanceCommand command,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var formValues = new JsonArray
        {
            (JsonNode)new JsonObject
            {
                ["name"] = "标题",
                ["value"] = command.Title,
            },
        };
        if (!string.IsNullOrWhiteSpace(command.Summary))
        {
            formValues.Add((JsonNode)new JsonObject
            {
                ["name"] = "摘要",
                ["value"] = command.Summary!,
            });
        }

        if (command.CorrelationFieldName is { } fieldName && command.CorrelationValue is { } fieldValue)
        {
            // 将镜像记录标识写入部署方指定的文本字段，后续详情查询可核验实例来源。
            formValues.Add((JsonNode)new JsonObject { ["name"] = fieldName, ["value"] = fieldValue });
        }

        var payload = new JsonObject
        {
            ["originatorUserId"] = command.OriginatorUserId,
            ["processCode"] = command.ProcessCode,
            ["deptId"] = command.DeptId,
            ["microappAgentId"] = command.AgentId,
            ["formComponentValues"] = formValues,
            ["requestId"] = command.RequestId,
        }.ToJsonString();
        var client = httpClientFactory.CreateClient(HttpClientName);
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            "https://api.dingtalk.com/v1.0/workflow/processInstances")
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("x-acs-dingtalk-access-token", accessToken);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        HttpResponseMessage response;
        try
        {
            response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (HttpRequestException)
        {
            throw new DingTalkTransportException(
                DingTalkTransportFailureKind.Transient,
                "The DingTalk workflow endpoint could not be reached.");
        }

        using (response)
        {
            var body = await BoundedHttpContent.ReadAsStringAsync(response.Content, 2 * 1024 * 1024, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw new DingTalkTransportException(
                    ClassifyHttpStatus(response.StatusCode),
                    "The DingTalk workflow endpoint returned an error response.");
            }

            return ParseCreateProcessInstanceResponse(body);
        }
    }

    public async ValueTask<DingTalkProcessInstanceSnapshot> GetProcessInstanceAsync(
        string accessToken,
        string processInstanceId,
        CancellationToken cancellationToken,
        string? correlationFieldName = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var client = httpClientFactory.CreateClient(LookupHttpClientName);
        var url =
            $"https://api.dingtalk.com/v1.0/workflow/processInstances?processInstanceId={Uri.EscapeDataString(processInstanceId)}";
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add("x-acs-dingtalk-access-token", accessToken);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        HttpResponseMessage response;
        try
        {
            response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (HttpRequestException)
        {
            throw new DingTalkTransportException(
                DingTalkTransportFailureKind.Transient,
                "The DingTalk workflow endpoint could not be reached.");
        }

        using (response)
        {
            var body = await BoundedHttpContent.ReadAsStringAsync(response.Content, 2 * 1024 * 1024, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw new DingTalkTransportException(
                    ClassifyHttpStatus(response.StatusCode),
                    "The DingTalk workflow endpoint returned an error response.");
            }

            return ParseProcessInstanceSnapshot(body, processInstanceId, correlationFieldName);
        }
    }

    /// <summary>以静态节点构造卡片投递协议，保持路由与卡片参数类型。</summary>
    /// <param name="command">已经编译和校验的外部调用参数。</param>
    private static string BuildPayload(DingTalkCreateAndDeliverCommand command)
    {
        var cardParamMap = new JsonObject();
        foreach (var pair in command.CardParamMap)
        {
            cardParamMap[pair.Key] = pair.Value;
        }

        var root = new JsonObject
        {
            ["cardTemplateId"] = command.CardTemplateId,
            ["outTrackId"] = command.OutTrackId,
            ["openSpaceId"] = command.OpenSpaceId,
            ["cardData"] = new JsonObject
            {
                ["cardParamMap"] = cardParamMap,
            },
            ["imRobotOpenSpaceModel"] = new JsonObject
            {
                ["supportForward"] = false,
            },
            ["imRobotOpenDeliverModel"] = new JsonObject
            {
                ["spaceType"] = "IM_ROBOT",
                ["robotCode"] = command.RobotCode,
            },
        };
        if (!string.IsNullOrWhiteSpace(command.CallbackRouteKey))
        {
            root["callbackRouteKey"] = command.CallbackRouteKey;
        }

        return root.ToJsonString();
    }

    private static DingTalkAccessToken ParseAccessToken(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            var errCode = root.TryGetProperty("errcode", out var errCodeElement)
                ? errCodeElement.GetInt32()
                : -1;
            if (errCode != 0)
            {
                throw new DingTalkTransportException(
                    ClassifyTokenError(errCode),
                    "The DingTalk token endpoint rejected the request.");
            }

            if (!root.TryGetProperty("access_token", out var tokenElement)
                || tokenElement.GetString() is not { Length: > 0 } token)
            {
                throw new DingTalkTransportException(
                    DingTalkTransportFailureKind.Transient,
                    "The DingTalk token response did not include an access token.");
            }

            var expiresIn = root.TryGetProperty("expires_in", out var expiresElement)
                ? expiresElement.GetInt32()
                : 7200;
            if (expiresIn < 60)
            {
                expiresIn = 60;
            }

            return new DingTalkAccessToken(
                token,
                DateTimeOffset.UtcNow.AddSeconds(expiresIn));
        }
        catch (JsonException)
        {
            throw new DingTalkTransportException(
                DingTalkTransportFailureKind.Transient,
                "The DingTalk token response was invalid.");
        }
    }

    private static string ParseCreateAndDeliverResponse(string body, DingTalkCreateAndDeliverCommand command)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            if (HasProperty(root, "success", JsonValueKind.False, out _))
                throw new DingTalkTransportException(
                    DingTalkTransportFailureKind.Permanent, "The DingTalk card endpoint rejected the request.");

            // 卡片创建成功后，仍须确认唯一的机器人单聊目标实际受理了投放。
            if (!HasProperty(root, "success", JsonValueKind.True, out _) ||
                !HasProperty(root, "result", JsonValueKind.Object, out var result) ||
                !HasProperty(result, "outTrackId", JsonValueKind.String, out var trackId) ||
                !string.Equals(trackId.GetString(), command.OutTrackId, StringComparison.Ordinal) ||
                !HasProperty(result, "deliverResults", JsonValueKind.Array, out var deliveries) ||
                deliveries.GetArrayLength() != 1)
                throw new DingTalkTransportException(
                    DingTalkTransportFailureKind.Unknown, "The card response did not confirm acceptance.");

            const string prefix = "dtv1.card//IM_ROBOT.";
            var destination = deliveries[0];
            if (!command.OpenSpaceId.StartsWith(prefix, StringComparison.Ordinal) ||
                !HasProperty(destination, "spaceType", JsonValueKind.String, out var spaceType) ||
                !string.Equals(spaceType.GetString(), "IM_ROBOT", StringComparison.Ordinal) ||
                !HasProperty(destination, "spaceId", JsonValueKind.String, out var spaceId) ||
                !string.Equals(spaceId.GetString(), command.OpenSpaceId[prefix.Length..], StringComparison.Ordinal))
                throw new DingTalkTransportException(
                    DingTalkTransportFailureKind.Unknown, "The card response did not identify the requested destination.");

            if (HasProperty(destination, "success", JsonValueKind.False, out _))
                throw new DingTalkTransportException(
                    DingTalkTransportFailureKind.Permanent, "The DingTalk card endpoint rejected the destination.");
            if (!HasProperty(destination, "success", JsonValueKind.True, out _))
                throw new DingTalkTransportException(
                    DingTalkTransportFailureKind.Unknown, "The card response did not confirm acceptance.");

            return command.OutTrackId;
        }
        catch (JsonException)
        {
            throw new DingTalkTransportException(
                DingTalkTransportFailureKind.Unknown,
                "The DingTalk card response was invalid.");
        }
    }

    private static bool HasProperty(JsonElement element, string name, JsonValueKind kind, out JsonElement value)
    {
        value = default;
        return element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out value) && value.ValueKind == kind;
    }

    private static string ParseCreateProcessInstanceResponse(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            if (root.TryGetProperty("instanceId", out var instanceElement)
                && instanceElement.GetString() is { Length: > 0 } instanceId)
            {
                return instanceId;
            }

            throw new DingTalkTransportException(
                DingTalkTransportFailureKind.Transient,
                "The DingTalk workflow response did not include a process instance identifier.");
        }
        catch (JsonException)
        {
            throw new DingTalkTransportException(
                DingTalkTransportFailureKind.Transient,
                "The DingTalk workflow response was invalid.");
        }
    }

    private static DingTalkProcessInstanceSnapshot ParseProcessInstanceSnapshot(
        string body,
        string processInstanceId,
        string? correlationFieldName)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            if (!root.TryGetProperty("result", out var resultElement))
            {
                throw new DingTalkTransportException(
                    DingTalkTransportFailureKind.Transient,
                    "The DingTalk workflow response did not include a result payload.");
            }

            var status = resultElement.TryGetProperty("status", out var statusElement)
                ? statusElement.GetString() ?? string.Empty
                : string.Empty;
            var result = resultElement.TryGetProperty("result", out var resultValueElement)
                ? resultValueElement.GetString()
                : null;
            var businessId = resultElement.TryGetProperty("businessId", out var businessIdElement)
                ? businessIdElement.GetString()
                : null;
            if (string.IsNullOrWhiteSpace(status))
            {
                throw new DingTalkTransportException(
                    DingTalkTransportFailureKind.Transient,
                    "The DingTalk workflow response did not include a status.");
            }

            return new DingTalkProcessInstanceSnapshot(
                processInstanceId,
                status,
                result,
                businessId,
                HasProperty(resultElement, "originatorUserId", JsonValueKind.String, out var originator) ? originator.GetString() : null,
                ReadUniqueCorrelation(resultElement, correlationFieldName));
        }
        catch (JsonException)
        {
            throw new DingTalkTransportException(
                DingTalkTransportFailureKind.Transient,
                "The DingTalk workflow response was invalid.");
        }
    }

    private static string? ReadUniqueCorrelation(JsonElement result, string? fieldName)
    {
        if (fieldName is null || !HasProperty(result, "formComponentValues", JsonValueKind.Array, out var fields))
            return null;

        string? value = null;
        foreach (var field in fields.EnumerateArray())
        {
            if (!HasProperty(field, "name", JsonValueKind.String, out var name) || name.GetString() != fieldName)
                continue;

            // 有重复字段或值类型不匹配时不能仅挑选一个值作为对账证据。
            if (value is not null || !HasProperty(field, "value", JsonValueKind.String, out var content))
                return null;
            value = content.GetString();
        }

        return value;
    }

    private static DingTalkTransportFailureKind ClassifyHttpStatus(System.Net.HttpStatusCode statusCode) =>
        statusCode switch
        {
            System.Net.HttpStatusCode.TooManyRequests => DingTalkTransportFailureKind.RateLimited,
            >= System.Net.HttpStatusCode.InternalServerError => DingTalkTransportFailureKind.Transient,
            _ => DingTalkTransportFailureKind.Permanent,
        };

    private static DingTalkTransportFailureKind ClassifyTokenError(int errCode) =>
        errCode switch
        {
            88 or 90018 => DingTalkTransportFailureKind.RateLimited,
            40014 or 40089 or 40091 => DingTalkTransportFailureKind.Permanent,
            _ => DingTalkTransportFailureKind.Transient,
        };
}
