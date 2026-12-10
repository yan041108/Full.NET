using System.Security.Cryptography;
using System.Text;
using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Identity.Authorization;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Identity.Domain;
using Full.NET.Modules.Identity.Features.AcceptTenantInvitation;
using Full.NET.Modules.Identity.Features.AccountChallenges;
using Full.NET.Modules.Identity.Features.ManageTenantMembers;
using Full.NET.Modules.Identity.Features.ManageTenantMembers.Persistence;
using Full.NET.Modules.Identity.Features.ManageTenantOwnership;
using Full.NET.Modules.Identity.Features.TenantSeatOperations;
using Full.NET.Modules.Identity.Persistence;
using Full.NET.Modules.Identity.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Hosting;
using IdentityUser = Full.NET.Modules.Identity.Domain.IdentityUser;

namespace Full.NET.Modules.Identity.Features.Bootstrap;

/// <summary>平台开通时写入默认角色、成员和耐久席位意图。账号恢复和席位确认在本地事务之外运行。</summary>
internal sealed class TenantIdentityBootstrap(
    IQueryExecutor queries, ICommandExecutor commands,
    TenantDefaultRoleInitializer roleInitializer, ICurrentTenantContextWriter scope, IActiveTenantContextResolver tenants,
    ICurrentSessionAuthorization sessions, IPermissionSnapshotReader permissions,
    IStrongReauthenticationProvider reauthentication, IHostEnvironment environment,
    TenantOwnerAccountGuard accounts, TenantSeatOperationProcessor seats, IPasswordHasher<IdentityUser> passwords,
    IClock clock, IIdGenerator ids) : ITenantIdentityBootstrap
{
    public async Task<bool> CanInitializeAsync(CancellationToken cancellationToken)
    {
        var actor = await sessions.AuthorizeAsync(TenantIdentityBootstrapPermissions.Initialize, cancellationToken).ConfigureAwait(false);
        return actor is { TenantId: null }
            && (await permissions.ReadAsync(actor.UserId, "host", null, cancellationToken).ConfigureAwait(false)).IsSuperAdministrator;
    }

    public async Task<Result<TenantInitialMember[]>> InitializeAsync(Guid tenantId, InitializeTenantIdentityRequest request,
        CancellationToken cancellationToken)
    {
        var actor = await sessions.AuthorizeAsync(TenantIdentityBootstrapPermissions.Initialize, cancellationToken).ConfigureAwait(false);
        if (actor is null || actor.TenantId is not null
            || !(await permissions.ReadAsync(actor.UserId, "host", null, cancellationToken).ConfigureAwait(false)).IsSuperAdministrator)
            return Failure<TenantInitialMember[]>("identity.tenant_bootstrap.forbidden", "Only a platform super administrator can initialize tenant identities.", ErrorType.Forbidden);

        var tenant = await tenants.ResolveActiveByIdAsync(tenantId, cancellationToken).ConfigureAwait(false);
        if (tenant is null)
            return Failure<TenantInitialMember[]>("identity.tenant_bootstrap.tenant_not_found", "The active tenant was not found.", ErrorType.NotFound);

        var rolesOnly = request.Owner is null && request.Admin is null && request.Member is null;
        var input = rolesOnly ? Result<InitialAccount[]>.Success([]) : Validate(request);
        if (request.CurrentPassword?.Length > 1024 || request.TotpCode?.Length > 32)
            input = InvalidInput();
        if (!input.IsSuccess) return Result<TenantInitialMember[]>.Failure(input.Error!);
        if (environment.IsProduction() && !reauthentication.IsProductionEligible)
            return Failure<TenantInitialMember[]>(IdentityErrorCodes.TenantOwnershipStrongAuthenticationRequired,
                "Production ownership changes require an eligible strong reauthentication provider.", ErrorType.Forbidden);

        var proof = await reauthentication.VerifyAsync(actor.UserId, request.CurrentPassword ?? string.Empty, request.TotpCode,
            cancellationToken).ConfigureAwait(false);
        if (!proof.IsSuccess) return Result<TenantInitialMember[]>.Failure(proof.Error!);
        var current = await sessions.AuthorizeAsync(TenantIdentityBootstrapPermissions.Initialize, cancellationToken).ConfigureAwait(false);
        if (current != actor
            || !(await permissions.ReadAsync(actor.UserId, "host", null, cancellationToken).ConfigureAwait(false)).IsSuperAdministrator)
            return Failure<TenantInitialMember[]>("identity.tenant_bootstrap.forbidden", "The original platform session is no longer authorized.", ErrorType.Forbidden);

        if (rolesOnly)
        {
            var roles = await roleInitializer.WithTenantLockAsync(tenantId, async token =>
            {
                var ensured = await roleInitializer.EnsureRolesCoreAsync(tenantId, token).ConfigureAwait(false);
                if (ensured.IsSuccess)
                    await WriteAuditAsync(tenantId, null, actor.UserId, "identity.tenant_bootstrap.roles_initialized", token)
                        .ConfigureAwait(false);
                return ensured;
            }, cancellationToken).ConfigureAwait(false);
            return roles.IsSuccess ? Result<TenantInitialMember[]>.Success([]) : Result<TenantInitialMember[]>.Failure(roles.Error!);
        }

        var staged = await roleInitializer.WithTenantLockAsync(tenantId,
            token => StageAsync(tenant, actor.UserId, input.Value!, token), cancellationToken).ConfigureAwait(false);
        if (!staged.IsSuccess) return Result<TenantInitialMember[]>.Failure(staged.Error!);

        var members = new List<TenantInitialMember>(staged.Value!.Length);
        foreach (var member in staged.Value)
        {
            if (member.OperationId is Guid operationId)
            {
                var activated = await seats.ProcessAsync(operationId, cancellationToken).ConfigureAwait(false);
                if (!activated.IsSuccess) return Result<TenantInitialMember[]>.Failure(activated.Error!);
                members.Add(member.Summary with { Status = activated.Value ? TenantMemberStatuses.Active : TenantMemberStatuses.Pending });
            }
            else
            {
                members.Add(member.Summary);
            }
        }
        return Result<TenantInitialMember[]>.Success([.. members]);
    }

    private async Task<Result<StagedMember[]>> StageAsync(TenantContext tenant, Guid actorId, InitialAccount[] input, CancellationToken token)
    {
        var roles = await roleInitializer.EnsureRolesCoreAsync(tenant.Id, token).ConfigureAwait(false);
        if (!roles.IsSuccess) return Result<StagedMember[]>.Failure(roles.Error!);

        var members = new List<StagedMember>(input.Length);
        foreach (var account in input)
        {
            var member = await StageAccountAsync(tenant, actorId, account, token).ConfigureAwait(false);
            if (!member.IsSuccess) return Result<StagedMember[]>.Failure(member.Error!);
            members.Add(member.Value!);
        }
        return Result<StagedMember[]>.Success([.. members]);
    }

    private async Task<Result<StagedMember>> StageAccountAsync(TenantContext tenant, Guid actorId, InitialAccount account,
        CancellationToken token)
    {
        var requestKey = "tenant-bootstrap:" + account.Role.ToLowerInvariant();
        var requestHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
            $"{account.NormalizedUsername}\n{account.Email}")));
        var operation = await seats.FindRequestAsync(tenant.Id, requestKey, token).ConfigureAwait(false);
        if (operation is not null)
        {
            if (operation.RequestHash != requestHash)
                return Conflict();
            return await ResumeAsync(tenant, account, operation, token).ConfigureAwait(false);
        }

        var user = await queries.QuerySingleOrDefaultAsync<IdentityUserRecord>(IdentitySql.FindUserByScopeAndUsername,
            IdentitySqlParameters.Create(("ScopeKey", "host"), ("NormalizedUsername", account.NormalizedUsername)), token).ConfigureAwait(false);
        Guid userId;
        if (account.Email is null)
        {
            if (user is not { IsActive: true, RetiredAtUtc: null }
                || await accounts.LockAsync(user.Id, token).ConfigureAwait(false) != user.Id)
                return Conflict();
            user = await queries.QuerySingleOrDefaultAsync<IdentityUserRecord>(IdentitySql.FindHostUserById,
                IdentitySqlParameters.Create(("UserId", user.Id)), token).ConfigureAwait(false);
            if (user is not { IsActive: true, RetiredAtUtc: null }) return Conflict();
            userId = user.Id;
        }
        else
        {
            if (user is not null || await queries.QuerySingleOrDefaultAsync<IdentityUserRecord>(AccountLifecycleSql.FindUserByProfileEmail,
                IdentitySqlParameters.Create(("Email", account.Email)), token).ConfigureAwait(false) is not null)
                return Conflict();
            userId = await CreateAccountAsync(account, token).ConfigureAwait(false);
        }

        var now = clock.UtcNow;
        return await IdentityTenantInvitationScope.RunAsync(scope, tenant, async () =>
        {
            var existing = await queries.QuerySingleOrDefaultAsync<TenantMemberRecord>(TenantMembershipSql.FindMemberByTenantAndUser,
                IdentitySqlParameters.Create(("UserId", userId)), token).ConfigureAwait(false);
            if (existing is not null)
                return existing.Status == TenantMemberStatuses.Active && existing.MemberRole == account.Role
                    ? Result<StagedMember>.Success(new(ToSummary(userId, account, existing.Status), null))
                    : Conflict();
            if (account.Role == TenantMemberRoles.Owner
                && await queries.QuerySingleOrDefaultAsync<int>(TenantOwnershipSql.CountOwners,
                    cancellationToken: token).ConfigureAwait(false) != 0)
                return Conflict();

            var memberId = ids.NewId();
            var operationId = ids.NewId();
            if (await commands.ExecuteAsync(TenantMembershipSql.InsertMember, IdentitySqlParameters.Create(
                ("Id", memberId), ("UserId", userId), ("MemberRole", account.Role), ("Status", TenantMemberStatuses.Pending),
                ("CreatedAtUtc", now), ("UpdatedAtUtc", now), ("Version", 1)), token).ConfigureAwait(false) != 1)
                throw new InvalidOperationException("Tenant initial membership was not persisted.");
            await seats.EnlistAsync(new TenantSeatOperation(operationId, requestKey, tenant.Id, userId, memberId, null,
                null, null, 1, null, TenantSeatPhases.Requested, requestHash, null, now, now, null, null, 1, 1),
                token).ConfigureAwait(false);
            await WriteAuditAsync(tenant.Id, userId, actorId, "identity.tenant_bootstrap.member_staged", token).ConfigureAwait(false);
            return Result<StagedMember>.Success(new(ToSummary(userId, account, TenantMemberStatuses.Pending), operationId));
        }).ConfigureAwait(false);
    }

    private async Task WriteAuditAsync(Guid tenantId, Guid? userId, Guid actorId, string auditCode, CancellationToken token)
    {
        var audit = new AuthAuditEvent(ids.NewId(), userId, null, string.Empty, "tenant_identity.initialized",
            auditCode, true, null, null, tenantId, clock.UtcNow, actorId);
        if (await commands.ExecuteAsync(IdentitySql.InsertAuthAudit, audit, token).ConfigureAwait(false) != 1)
            throw new InvalidOperationException("Tenant bootstrap audit was not persisted.");
    }

    private async Task<Guid> CreateAccountAsync(InitialAccount account, CancellationToken token)
    {
        var user = new IdentityUser(ids.NewId(), null, "host", account.Username, account.NormalizedUsername,
            account.Username, string.Empty, true, 0, null, ids.NewId().ToString("N"), clock.UtcNow, null, 1);
        // 未知的随机初始凭据不交付给任何人，接收人通过现有邮箱恢复验证自行设密。
        var hash = passwords.HashPassword(user, Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32)));
        if (await commands.ExecuteAsync(IdentitySql.InsertUser, new IdentityUserRecord(user.Id, null, "host",
            user.Username, user.NormalizedUsername, user.DisplayName, hash, true, 0, null, user.SecurityStamp,
            user.CreatedAtUtc, null, 1, user.PreferredLocale, user.ProfileVersion, user.AccountType, true,
            user.PasswordChangedAtUtc), token).ConfigureAwait(false) != 1)
            throw new InvalidOperationException("Tenant initial account was not persisted.");
        if (await commands.ExecuteAsync(AccountLifecycleSql.InsertUserProfileEmail,
            IdentitySqlParameters.Create(("UserId", user.Id), ("Nickname", user.DisplayName), ("Email", account.Email)),
            token).ConfigureAwait(false) != 1)
            throw new InvalidOperationException("Tenant initial account email was not persisted.");
        return user.Id;
    }

    private Task<Result<StagedMember>> ResumeAsync(TenantContext tenant, InitialAccount account, TenantSeatOperation operation,
        CancellationToken token) => IdentityTenantInvitationScope.RunAsync(scope, tenant, async () =>
    {
        var member = await queries.QuerySingleOrDefaultAsync<TenantMemberRecord>(TenantMembershipSql.FindMemberByTenantAndUser,
            IdentitySqlParameters.Create(("UserId", operation.UserId)), token).ConfigureAwait(false);
        if (member is null || member.Id != operation.MemberId) return Conflict();
        if (operation.Phase == TenantSeatPhases.Activated)
            return member.Status == TenantMemberStatuses.Active && member.MemberRole == account.Role
                ? Result<StagedMember>.Success(new(ToSummary(member.UserId, account, member.Status), null)) : Conflict();

        if (operation.Phase == TenantSeatPhases.Cancelled)
        {
            if (member.Status != TenantMemberStatuses.Removed || member.Version != operation.MemberVersion + 1
                || operation.ErrorCode is not ("identity.seat_operation.quota_rejected" or "identity.seat_operation.confirm_rejected"))
                return Conflict();
            if (account.Role == TenantMemberRoles.Owner
                && await queries.QuerySingleOrDefaultAsync<int>(TenantOwnershipSql.CountOwners,
                    cancellationToken: token).ConfigureAwait(false) != 0)
                return Conflict();
            var changed = await commands.ExecuteAsync(TenantMembershipSql.UpdateMember, IdentitySqlParameters.Create(
                ("MemberId", member.Id), ("MemberRole", account.Role), ("Status", TenantMemberStatuses.Pending),
                ("UpdatedAtUtc", clock.UtcNow), ("Version", member.Version)), token).ConfigureAwait(false);
            if (changed != 1) return Conflict();
            var retried = await IdentityHostExecutionScope.RunAsync(scope,
                () => commands.ExecuteAsync(TenantSeatOperationSql.Retry, IdentitySqlParameters.Create(("Id", operation.Id),
                    ("TenantId", tenant.Id), ("MemberVersion", member.Version + 1), ("Version", operation.Version),
                    ("Now", clock.UtcNow)), token)).ConfigureAwait(false);
            if (retried != 1) return Conflict();
        }
        else if (member.Status != TenantMemberStatuses.Pending || member.MemberRole != account.Role)
        {
            return Conflict();
        }
        return Result<StagedMember>.Success(new(ToSummary(operation.UserId, account, TenantMemberStatuses.Pending), operation.Id));
    });

    private static TenantInitialMember ToSummary(Guid userId, InitialAccount account, string status) =>
        new(userId, account.Username, account.Role, status, account.Email is not null);

    private static Result<InitialAccount[]> Validate(InitializeTenantIdentityRequest request)
    {
        if (request.Owner is null)
            return InvalidInput();

        var accounts = new List<InitialAccount>(3);
        foreach (var (input, role) in new[] { (request.Owner, TenantMemberRoles.Owner),
            (request.Admin, TenantMemberRoles.Admin), (request.Member, TenantMemberRoles.Member) })
        {
            if (input is null) continue;
            var username = input.Username?.Trim() ?? string.Empty;
            var email = AccountChallengeService.NormalizeEmail(input.Email ?? string.Empty);
            if (username.Length is < 2 or > 64 || username.Any(char.IsControl)
                || (input.Email is not null && (email is null || email.Length > 256)))
                return InvalidInput();
            accounts.Add(new(username, username.ToUpperInvariant(), email, role));
        }

        var emails = accounts.Where(account => account.Email is not null).Select(account => account.Email).ToArray();
        return accounts.Select(account => account.NormalizedUsername).Distinct(StringComparer.Ordinal).Count() == accounts.Count
            && emails.Distinct(StringComparer.Ordinal).Count() == emails.Length
            ? Result<InitialAccount[]>.Success([.. accounts]) : InvalidInput();
    }

    private static Result<InitialAccount[]> InvalidInput() =>
        Failure<InitialAccount[]>("identity.tenant_bootstrap.invalid", "Provide an owner and distinct valid usernames and email addresses.", ErrorType.Validation);

    private static Result<StagedMember> Conflict() =>
        Failure<StagedMember>("identity.tenant_bootstrap.conflict", "An account, member, or owner conflicts with this setup.", ErrorType.Conflict);

    private static Result<T> Failure<T>(string code, string message, ErrorType type) =>
        Result<T>.Failure(new Error(code, message, type));

    private sealed record InitialAccount(string Username, string NormalizedUsername, string? Email, string Role);
    private sealed record StagedMember(TenantInitialMember Summary, Guid? OperationId);
}
