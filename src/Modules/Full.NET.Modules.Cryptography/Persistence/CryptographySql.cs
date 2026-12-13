using Full.NET.Data.Abstractions;

/// <summary>Cryptography 模块显式 SQL 语句；参数化访问，作用域在声明处标注。</summary>
namespace Full.NET.Modules.Cryptography.Persistence;

internal static class CryptographySql
{
    private const string KeyColumns =
        """
        Id, KeyKey, DisplayName, Description, Algorithm, Purpose,
        PublicKeyHex, PublicKeyFingerprint, Status, SortOrder,
        CreatedAtUtc, UpdatedAtUtc
        """;

    // 目录跨作用域共享，仅保存公钥元数据。签名路径另行要求宿主上下文。
    public static readonly SqlStatement ListKeys =
        new(
            "cryptography.list_keys",
            $"""
            SELECT {KeyColumns}
            FROM fn_cryptography_key
            ORDER BY SortOrder, KeyKey
            """,
            SqlDataScope.Global);

    public static readonly SqlStatement FindKeyById =
        new(
            "cryptography.find_key_by_id",
            $"""
            SELECT {KeyColumns}
            FROM fn_cryptography_key
            WHERE Id = @Id
            """,
            SqlDataScope.Global);

    public static readonly SqlStatement FindKeyByKeyKey =
        new(
            "cryptography.find_key_by_key_key",
            $"""
            SELECT {KeyColumns}
            FROM fn_cryptography_key
            WHERE KeyKey = @KeyKey
            """,
            SqlDataScope.HostOnly);

    public static readonly SqlStatement FindVerificationKey =
        new("cryptography.find_verification_key", FindKeyByKeyKey.Text, SqlDataScope.Global);
}
