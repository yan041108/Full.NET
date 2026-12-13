using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.Data.Dapper;
using Full.NET.Modules.Cryptography.Persistence;

namespace Full.NET.UnitTests.Cryptography;

/// <summary>验证公钥读取与宿主签名查询分别使用对应的数据边界。</summary>
[TestClass]
public sealed class CryptographyKeyScopeTests
{
    [TestMethod]
    public void Tenant_can_read_the_public_catalog_and_verification_key()
    {
        var tenant = new CurrentTenantAccessor();
        tenant.SetTenant(new TenantContext(Guid.CreateVersion7(), "qa", "QA"));

        SqlScopeGuard.Validate(CryptographySql.ListKeys, tenant);
        SqlScopeGuard.Validate(CryptographySql.FindKeyById, tenant);
        SqlScopeGuard.Validate(CryptographySql.FindVerificationKey, tenant);
        Assert.Throws<HostContextRequiredException>(() => SqlScopeGuard.Validate(CryptographySql.FindKeyByKeyKey, tenant));
    }
}
