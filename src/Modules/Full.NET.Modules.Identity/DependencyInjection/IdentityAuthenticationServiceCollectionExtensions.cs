// Identity 认证相关 DI 扩展；Cookie、Bearer 与签名等方案注册。
using Full.NET.Hosting.Security;
using Full.NET.Modules.Identity.Configuration;
using Full.NET.Modules.Identity.Directory;
using Full.NET.Modules.Identity.Features.ManageHostApiKeys;
using Full.NET.Modules.Identity.Features.ManageTotp;
using Full.NET.Modules.Identity.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Full.NET.Modules.Identity.DependencyInjection;

/// <summary>Identity 认证相关 DI 扩展；Cookie、Bearer 与签名等方案注册。</summary>
internal static class IdentityAuthenticationServiceCollectionExtensions
{
    internal static IServiceCollection AddIdentityAuthentication(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // 命名 Scheme 的配置委托不具备幂等性，重复注册会在解析 AuthenticationOptions 时失败。
        if (services.Any(descriptor =>
                descriptor.ServiceType
                == typeof(IdentityAuthenticationRegistrationMarker)))
        {
            return services;
        }

        services.TryAddSingleton<IdentityAuthenticationRegistrationMarker>();
        // 当前会话授权依赖请求上下文；独立宿主无需额外补注册，已有宿主定制仍由 TryAdd 保留。
        services.AddHttpContextAccessor();
        services.TryAddScoped<HttpRequestAuthorityMemo>();
        services.TryAddScoped<AccessSessionValidator>();
        services.TryAddScoped<Full.NET.Realtime.IRealtimeConnectionAuthorizer, RealtimeConnectionAuthorizer>();
        services.TryAddScoped<Full.NET.Modules.Identity.Contracts.ICurrentSessionAuthorization, CurrentSessionAuthorization>();
        services.TryAddScoped<Full.NET.Modules.Identity.Contracts.IIndependentCurrentSessionAuthorization, IndependentCurrentSessionAuthorization>();
        services.TryAddScoped<Full.NET.Modules.Identity.Contracts.ICurrentApiKeyAuthorization, CurrentApiKeyAuthorization>();
        services.TryAddScoped<Full.NET.Modules.Identity.Contracts.IBackgroundSessionBindingValidator, BackgroundSessionBindingValidator>();
        services.TryAddScoped<Full.NET.Modules.Identity.Contracts.IBackgroundSessionAuthorization, BackgroundSessionAuthorization>();
        services.TryAddScoped<FullNetJwtBearerEvents>();
        // Data Protection 由宿主 AddFullNetDataProtection 统一配置共享 Key Ring，禁止此处裸注册。
        services.TryAddSingleton<TotpSecretProtector>();
        services.TryAddSingleton<LdapBindPasswordProtector>();
        services.TryAddSingleton<OAuthClientSecretProtector>();
        services.TryAddSingleton<ILdapDirectoryClient, DirectoryServicesLdapClient>();

        var enableTotpStrongReauthentication = configuration.GetValue(
            $"{IdentityOptions.SectionName}:EnableTotpStrongReauthentication",
            false);
        if (enableTotpStrongReauthentication)
        {
            services.TryAddScoped<
                IStrongReauthenticationProvider,
                TotpStrongReauthenticationProvider>();
        }
        else
        {
            services.TryAddScoped<
                IStrongReauthenticationProvider,
                PasswordReauthenticationProvider>();
        }

        services.TryAddScoped<TotpEnrollmentService>();
        services.TryAddScoped<ApiKeyAuthenticationService>();
        services.TryAddScoped<SignatureAuthenticationService>();
        services.TryAddSingleton<RsaSigningKeyRing>();
        services.TryAddSingleton<IRandomTokenGenerator, CryptographicTokenGenerator>();
        services.TryAddSingleton<IAccessTokenIssuer, JwtAccessTokenIssuer>();
        services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme =
                    SmartAuthenticationDefaults.AuthenticationScheme;
                options.DefaultChallengeScheme =
                    JwtBearerDefaults.AuthenticationScheme;
            })
            .AddPolicyScheme(
                SmartAuthenticationDefaults.AuthenticationScheme,
                "Authorization Bearer or ApiKey",
                options =>
                {
                    options.ForwardDefaultSelector = context =>
                    {
                        var authorization =
                            context.Request.Headers.Authorization.ToString();
                        // MCP 的专用受众必须在租户解析前认证；仅对精确 MCP 路径选择该方案。
                        if (context.Request.Path.Equals("/api/v1/ai/mcp")
                            && authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                            return Full.NET.Modules.Identity.Contracts.McpResourceAuthentication.Scheme;
                        return authorization.StartsWith(
                                "ApiKey ",
                                StringComparison.OrdinalIgnoreCase)
                            ? ApiKeyAuthenticationDefaults.AuthenticationScheme
                            : JwtBearerDefaults.AuthenticationScheme;
                    };
                })
            .AddJwtBearer(options => options.MapInboundClaims = false)
            .AddJwtBearer(Full.NET.Modules.Identity.Contracts.McpResourceAuthentication.Scheme, options => options.MapInboundClaims = false)
            .AddScheme<AuthenticationSchemeOptions, ApiKeyAuthenticationHandler>(
                ApiKeyAuthenticationDefaults.AuthenticationScheme,
                _ => { })
            .AddScheme<AuthenticationSchemeOptions, SignatureAuthenticationHandler>(
                SignatureAuthenticationDefaults.AuthenticationScheme,
                _ => { });
        services.AddOptions<JwtBearerOptions>(
                JwtBearerDefaults.AuthenticationScheme)
            .Configure<RsaSigningKeyRing, IOptions<IdentityOptions>>(
                (jwt, keyRing, identityOptions) =>
                {
                    var settings = identityOptions.Value;
                    jwt.MapInboundClaims = false;
                    jwt.EventsType = typeof(FullNetJwtBearerEvents);
                    jwt.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidateIssuerSigningKey = true,
                        IssuerSigningKeys = keyRing.ValidationKeys,
                        ValidateIssuer = true,
                        ValidIssuer = settings.Issuer,
                        ValidateAudience = true,
                        ValidAudience = settings.Audience,
                        ValidateLifetime = true,
                        RequireExpirationTime = true,
                        RequireSignedTokens = true,
                        ClockSkew = TimeSpan.FromSeconds(30),
                        NameClaimType = JwtRegisteredClaimNames.Name,
                    };
                });

        return services;
    }
}

internal sealed class IdentityAuthenticationRegistrationMarker;
