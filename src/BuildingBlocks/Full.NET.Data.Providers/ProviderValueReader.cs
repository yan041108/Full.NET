using System.Collections;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;

namespace Full.NET.Data.Providers;

/// <summary>还原 Oracle 与空值分开编码的空字符串，保持 RAW 的网络字节序。</summary>
/// <param name="inner">底层结果读取器；释放此包装器时一并释放。</param>
internal sealed class ProviderValueReader(DbDataReader inner) : DbDataReader
{
    private readonly DbDataReader _inner = inner;
    private readonly bool _oracle = inner is not Npgsql.NpgsqlDataReader;
    private enum Conversion { None, Boolean, Int32, Int64 }
    // 列序号只在当前结果集内有效；切换结果集时必须丢弃转换表。
    private Conversion[]? _fieldTypes;

    // Dapper 在读取首行之前按列类型选择记录构造函数。仅将基线的布尔投影转换为 bool。
    private static readonly HashSet<string> BooleanColumns = new(StringComparer.OrdinalIgnoreCase)
    {
        "isknowledgeanswer", "isgenerating", "generationcancellationrequested", "isrevoked", "refused",
        "isenabled", "isdeleted", "baselinesupports", "candidatesupports", "isdefault",
        "legacytracked", "issettled", "isauthenticated", "succeeded", "ispurging",
        "ishot", "isrecommended", "isactive", "usetls", "issystem",
        "ishidden", "iskeepalive", "isaffix", "isembedded", "emailverified",
        "isretired", "ispublicregistrationenabled", "issuperadministrator", "mustchangepassword", "allowconcurrentexecutions",
        "canreplay", "haspauseintent", "channeloptedout", "marketingconsentgranted", "emergencyoverrideallowed",
        "isprimary", "trustservercertificate", "isshared", "appliedtodelivery", "compensationrequested",
        "allowrelease", "cancellationrequested", "allowabstain",
    };

    private Conversion[] ReadTypes()
    {
        var types = new Conversion[FieldCount];
        // ODP.NET 的 GetSchemaTable 内部使用反射序列化。原生宿主按静态读取器的
        // 目标类型转换数值，不需要 JIT 下 Dapper 构造函数匹配所用的精度元数据。
        using var schema = _oracle && System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported
            && System.Text.Json.JsonSerializer.IsReflectionEnabledByDefault ? _inner.GetSchemaTable() : null;
        for (int i = 0; i < types.Length; i++)
        {
            var type = _inner.GetFieldType(i);
            if (type == typeof(short) && BooleanColumns.Contains(GetName(i))) types[i] = Conversion.Boolean;
            else if (schema is not null && (type == typeof(long) || type == typeof(decimal)))
            {
                var row = schema.Rows[i];
                if (row["NumericScale"] is not DBNull && Convert.ToInt32(row["NumericScale"]) == 0
                    && row["NumericPrecision"] is not DBNull)
                {
                    types[i] = Convert.ToInt32(row["NumericPrecision"]) switch
                    {
                        10 => Conversion.Int32,
                        19 => Conversion.Int64,
                        _ => Conversion.None
                    };
                }
            }
        }
        return types;
    }

    public override object this[int ordinal] => GetValue(ordinal);

    public override object this[string name] => GetValue(GetOrdinal(name));

    public override int Depth => _inner.Depth;

    public override int FieldCount => _inner.FieldCount;

    public override bool HasRows => _inner.HasRows;

    public override bool IsClosed => _inner.IsClosed;

    public override int RecordsAffected => _inner.RecordsAffected;

    public override bool GetBoolean(int ordinal) => Convert.ToBoolean(GetValue(ordinal), System.Globalization.CultureInfo.InvariantCulture);

    public override byte GetByte(int ordinal) => _inner.GetByte(ordinal);

    public override long GetBytes(
        int ordinal,
        long dataOffset,
        byte[]? buffer,
        int bufferOffset,
        int length) =>
        _inner.GetBytes(ordinal, dataOffset, buffer, bufferOffset, length);

    public override char GetChar(int ordinal) => _inner.GetChar(ordinal);

    public override long GetChars(
        int ordinal,
        long dataOffset,
        char[]? buffer,
        int bufferOffset,
        int length) =>
        _inner.GetChars(ordinal, dataOffset, buffer, bufferOffset, length);

    public override string GetDataTypeName(int ordinal) => _inner.GetDataTypeName(ordinal);

    public override DateTime GetDateTime(int ordinal) => _inner.GetDateTime(ordinal);

    public override decimal GetDecimal(int ordinal) => _inner.GetDecimal(ordinal);

    public override double GetDouble(int ordinal) => _inner.GetDouble(ordinal);

    [return: DynamicallyAccessedMembers(
        DynamicallyAccessedMemberTypes.PublicFields
        | DynamicallyAccessedMemberTypes.PublicProperties)]
    public override Type GetFieldType(int ordinal) =>
        (_fieldTypes ??= ReadTypes())[ordinal] switch
        {
            Conversion.Boolean => typeof(bool),
            Conversion.Int32 => typeof(int),
            Conversion.Int64 => typeof(long),
            _ => _inner.GetFieldType(ordinal)
        };

    public override float GetFloat(int ordinal) => _inner.GetFloat(ordinal);

    public override Guid GetGuid(int ordinal) => _oracle ? new((byte[])_inner.GetValue(ordinal), bigEndian: true) : _inner.GetGuid(ordinal);

    public override short GetInt16(int ordinal) => _inner.GetInt16(ordinal);

    public override int GetInt32(int ordinal) => _inner.GetInt32(ordinal);

    public override long GetInt64(int ordinal) => _inner.GetInt64(ordinal);

    public override string GetName(int ordinal) => _inner.GetName(ordinal);

    public override int GetOrdinal(string name) => _inner.GetOrdinal(name);

    public override string GetString(int ordinal) => (string)GetValue(ordinal);

    public override object GetValue(int ordinal)
    {
        var value = _inner.GetValue(ordinal);
        if (value is DBNull) return value;
        var type = GetFieldType(ordinal);
        if (type == typeof(bool)) return Convert.ToBoolean(value);
        if (type == typeof(int)) return Convert.ToInt32(value);
        if (type == typeof(long)) return Convert.ToInt64(value);
        return _oracle ? NormalizeValue(value) : value;
    }

    public override int GetValues(object[] values)
    {
        int count = Math.Min(values.Length, FieldCount);
        for (var i = 0; i < count; ++i) values[i] = GetValue(i);
        return count;
    }

    public override bool IsDBNull(int ordinal) => _inner.IsDBNull(ordinal);

    public override bool NextResult() { _fieldTypes = null; return _inner.NextResult(); }

    public override bool Read() => _inner.Read();

    public override Task<bool> ReadAsync(CancellationToken cancellationToken) =>
        _inner.ReadAsync(cancellationToken);

    public override Task<bool> NextResultAsync(CancellationToken cancellationToken)
    {
        _fieldTypes = null;
        return _inner.NextResultAsync(cancellationToken);
    }

    public override IEnumerator GetEnumerator() => _inner.GetEnumerator();

    protected override void Dispose(bool disposing)
    {
        if (disposing) _inner.Dispose();
        base.Dispose(disposing);
    }

    public override ValueTask DisposeAsync() => _inner.DisposeAsync();

    /// <summary>移除框架写入 Oracle 文本时添加的一层前缀，区分空字符串、数据库空值和原本带前缀的文本。</summary>
    /// <param name="value">来自使用框架编码约定的 Oracle 数据，不能用于外部数据库的任意文本。</param>
    internal static object NormalizeValue(object value) =>
        value is string text && text.StartsWith('\u0001') ? text[1..] : value;
}
