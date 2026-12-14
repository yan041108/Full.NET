using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Full.NET.Messaging.Abstractions;

/// <summary>
/// 数据库或 Connector 可机器比较的 CDC 位点；用于回退 producer fence 覆盖证明。
/// </summary>
public sealed class CdcDeliveryPosition
{
    /// <summary>
    /// MySQL ROW Binlog 提供商标识。
    /// </summary>
    public const string MySqlProvider = "mysql";

    /// <summary>
    /// SQL Server CDC 提供商标识。
    /// </summary>
    public const string SqlServerProvider = "sqlserver";

    /// <summary>PostgreSQL WAL 的绝对字节位置。</summary>
    public const string PostgreSqlProvider = "postgresql";

    /// <summary>Oracle LogMiner 的系统更改号。</summary>
    public const string OracleProvider = "oracle";

    /// <summary>已持久化的 WAL 偏移或 SCN，不能用时间戳代替。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? LogPosition { get; init; }

    /// <summary>记录生产者的 WAL 边界，或 Connect 已完整处理并提交的 WAL 下界。</summary>
    /// <param name="lastEventId">能关联到此位置的事件 ID；无法关联时为空。</param>
    /// <param name="walOffset">WAL 的绝对字节偏移；有效快照要求正值。</param>
    public static CdcDeliveryPosition ForPostgreSql(Guid? lastEventId, long walOffset) =>
        new() { Provider = PostgreSqlProvider, LastEventId = lastEventId, LogPosition = walOffset };

    /// <summary>记录生产者的 SCN 或 LogMiner 可恢复的读取下界。</summary>
    /// <param name="lastEventId">能关联到此位置的事件 ID；无法关联时为空。</param>
    /// <param name="scn">Oracle 系统更改号；有效快照要求正值。</param>
    public static CdcDeliveryPosition ForOracle(Guid? lastEventId, long scn) =>
        new() { Provider = OracleProvider, LastEventId = lastEventId, LogPosition = scn };

    /// <summary>
    /// 稳定的提供商标识，决定使用 <see cref="Binlog"/>、<see cref="Lsn"/> 或 <see cref="LogPosition"/>。
    /// </summary>
    public string Provider { get; init; } = string.Empty;

    /// <summary>
    /// 位点对应的最后一个事件 ID；用于 Producer Fence 与幂等表交叉校验。
    /// </summary>
    public Guid? LastEventId { get; init; }

    /// <summary>
    /// MySQL Binlog 文件与偏移坐标；Provider 为 <see cref="MySqlProvider"/> 时不为 null。
    /// </summary>
    public MySqlBinlogCoordinates? Binlog { get; init; }

    /// <summary>
    /// SQL Server CDC 提交 LSN 坐标；Provider 为 <see cref="SqlServerProvider"/> 时不为 null。
    /// </summary>
    public SqlServerCdcLsnCoordinates? Lsn { get; init; }


    /// <summary>
    /// 构造 MySQL Binlog 格式的 CDC 位点快照。
    /// </summary>
    /// <param name="lastEventId">该位点前最后处理的集成事件 ID。</param>
    /// <param name="file">Binlog 文件名，如 mysql-bin.000123。</param>
    /// <param name="position">Binlog 文件内的字节偏移。</param>
    /// <param name="completedGtidSet">Connect 持久化的已完成事务 GTID 集；仅用于可选时间观测，不参与文件位点覆盖判断。</param>
    public static CdcDeliveryPosition ForMySql(
        Guid? lastEventId,
        string file,
        long position, string? completedGtidSet = null) =>
        new()
        {
            Provider = MySqlProvider,
            LastEventId = lastEventId,
            Binlog = new MySqlBinlogCoordinates(file, position) { CompletedGtidSet = completedGtidSet },
        };

    /// <summary>
    /// 构造 SQL Server CDC LSN 字符串格式的位点快照。
    /// </summary>
    /// <param name="lastEventId">该位点前最后处理的集成事件 ID。</param>
    /// <param name="commitLsn">三段式十六进制 LSN 字符串。</param>
    /// <param name="changeLsn">Connector 已提交的事务内位置；可空。</param>
    /// <param name="eventSerialNo">同一事务内位置的事件序号；可空。</param>
    public static CdcDeliveryPosition ForSqlServer(
        Guid? lastEventId,
        string commitLsn, string? changeLsn = null, long? eventSerialNo = null) =>
        new()
        {
            Provider = SqlServerProvider,
            LastEventId = lastEventId,
            Lsn = new SqlServerCdcLsnCoordinates(commitLsn) { ChangeLsn = changeLsn, EventSerialNo = eventSerialNo },
        };

    /// <summary>
    /// 由 10 字节原始 LSN 字节数组构造 SQL Server CDC 位点快照。
    /// </summary>
    /// <param name="lastEventId">该位点前最后处理的集成事件 ID。</param>
    /// <param name="lsnBytes">长度为 10 的 LSN 原始字节。</param>
    public static CdcDeliveryPosition ForSqlServerBytes(Guid? lastEventId, byte[] lsnBytes) =>
        new()
        {
            Provider = SqlServerProvider,
            LastEventId = lastEventId,
            Lsn = SqlServerCdcLsnCoordinates.FromBytes(lsnBytes),
        };

    /// <summary>
    /// 使用源生成 JSON 上下文序列化为兼容形状的字符串。
    /// </summary>
    public string ToJson() =>
        JsonSerializer.Serialize(this, MessagingJsonSerializerContext.Default.CdcDeliveryPosition);

    /// <summary>
    /// 尝试从 JSON 字符串反序列化为有效位点；格式非法或字段缺失时返回 false。
    /// </summary>
    /// <param name="json">来源字符串。</param>
    /// <param name="position">解析成功时输出有效快照；返回失败时不得使用，即使该值非空。</param>
    /// <returns>JSON 能解析且坐标字段通过校验时返回 <see langword="true"/>。</returns>
    public static bool TryParse(string? json, out CdcDeliveryPosition? position)
    {
        position = null;
        if (string.IsNullOrWhiteSpace(json))
        {
            return false;
        }

        try
        {
            position = JsonSerializer.Deserialize(
                json,
                MessagingJsonSerializerContext.Default.CdcDeliveryPosition);
            return position is not null && position.IsValid();
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>
    /// 校验 Provider 与对应坐标字段的一致性；构造持久化快照前必须先通过本校验。
    /// </summary>
    public bool IsValid() =>
        Provider switch
        {
            PostgreSqlProvider or OracleProvider => LogPosition is > 0 && Lsn is null && Binlog is null,
            MySqlProvider => LogPosition is null && Binlog is not null && Binlog.IsValid(),
            SqlServerProvider => LogPosition is null && Lsn is not null && Lsn.IsValid(),
            _ => false,
        };

    /// <summary>
    /// 判断 <paramref name="connector"/> 位点是否已覆盖 <paramref name="producerFence"/>。
    /// </summary>
    /// <param name="producerFence">数据库侧 producer fence 位点。</param>
    /// <param name="connector">Connector 观测到的当前位点。</param>
    /// <returns>同一提供商且坐标足以证明覆盖时返回 <see langword="true"/>；不匹配或无法证明时返回 <see langword="false"/>。</returns>
    /// <remarks>SQL Server、PostgreSQL 和 Oracle 要求严格越过边界。MySQL 在可比较的 Binlog 文件内允许相同偏移。</remarks>
    public static bool ConnectorCoversProducerFence(
        CdcDeliveryPosition producerFence,
        CdcDeliveryPosition connector)
    {
        ArgumentNullException.ThrowIfNull(producerFence);
        ArgumentNullException.ThrowIfNull(connector);
        if (!string.Equals(producerFence.Provider, connector.Provider, StringComparison.Ordinal))
        {
            return false;
        }

        return producerFence.Provider switch
        {
            // 相等时仍可能有同一事务或同一 SCN 的其他事件，必须严格跨过边界。
            PostgreSqlProvider or OracleProvider => producerFence.IsValid() && connector.IsValid()
                && connector.LogPosition > producerFence.LogPosition,
            MySqlProvider when producerFence.Binlog is not null && connector.Binlog is not null => MySqlBinlogCoordinates.Covers(
                producerFence.Binlog, connector.Binlog),
            SqlServerProvider when producerFence.Lsn is not null && connector.Lsn is not null => SqlServerCdcLsnCoordinates.Covers(
                producerFence.Lsn, connector.Lsn),
            _ => false,
        };
    }
}

/// <summary>MySQL ROW Binlog 文件与偏移。</summary>
/// <param name="File">Binlog 文件名，如 mysql-bin.000123。</param>
/// <param name="Position">Binlog 文件内的字节偏移；非负整数。</param>
public sealed record MySqlBinlogCoordinates(string File, long Position)
{
    /// <summary>Connect 重启检查点中的已完成事务 GTID 集；缺失时不猜测时间 lag。</summary>
    public string? CompletedGtidSet { get; init; }

    /// <summary>
    /// 校验文件名非空且偏移非负。
    /// </summary>
    public bool IsValid() =>
        !string.IsNullOrWhiteSpace(File) && Position >= 0;

    internal static bool Covers(
        MySqlBinlogCoordinates producerFence,
        MySqlBinlogCoordinates connector)
    {
        if (string.IsNullOrWhiteSpace(producerFence.File) || string.IsNullOrWhiteSpace(connector.File)) return false;
        var fenceDot = producerFence.File.LastIndexOf('.');
        var connectorDot = connector.File.LastIndexOf('.');
        if (producerFence.Position < 0 || connector.Position < 0 || fenceDot <= 0 || connectorDot <= 0
            || !string.Equals(producerFence.File[..fenceDot], connector.File[..connectorDot], StringComparison.Ordinal)
            || !ExtractNumericSuffix(producerFence.File).HasValue || !ExtractNumericSuffix(connector.File).HasValue
            || ExtractNumericSuffix(producerFence.File) < 0 || ExtractNumericSuffix(connector.File) < 0)
            return false;
        var fileCompare = CompareBinlogFiles(producerFence.File, connector.File);
        return fileCompare switch
        {
            < 0 => true,
            > 0 => false,
            _ => connector.Position >= producerFence.Position,
        };
    }

    private static int CompareBinlogFiles(string left, string right)
    {
        var leftSuffix = ExtractNumericSuffix(left);
        var rightSuffix = ExtractNumericSuffix(right);
        if (leftSuffix.HasValue && rightSuffix.HasValue)
        {
            var numericCompare = leftSuffix.Value.CompareTo(rightSuffix.Value);
            if (numericCompare != 0)
            {
                return numericCompare;
            }
        }

        return string.Compare(left, right, StringComparison.Ordinal);
    }

    private static long? ExtractNumericSuffix(string fileName)
    {
        var lastDot = fileName.LastIndexOf('.');
        if (lastDot < 0 || lastDot == fileName.Length - 1)
        {
            return null;
        }

        return long.TryParse(
            fileName[(lastDot + 1)..],
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out var suffix)
            ? suffix
            : null;
    }
}

/// <summary>SQL Server CDC 提交 LSN 坐标。</summary>
/// <param name="CommitLsn">三段式十六进制 LSN 字符串，格式为 AAAAAAAA:BBBBBBBB:CCCC。</param>
public sealed record SqlServerCdcLsnCoordinates(string CommitLsn)
{
    /// <summary>Connector 已提交的事务内位置；缺失时不得用相同提交 LSN 推断覆盖。</summary>
    public string? ChangeLsn { get; init; }

    /// <summary>同一事务内位置的事件序号。</summary>
    public long? EventSerialNo { get; init; }

    /// <summary>
    /// 校验 LSN 字符串是否符合三段式十六进制格式。
    /// </summary>
    public bool IsValid() => TryParseLsn(CommitLsn, out _);

    /// <summary>
    /// 从 10 字节原始二进制 LSN 转换为三段式十六进制字符串表示。
    /// </summary>
    /// <param name="lsnBytes">长度必须为 10 的 LSN 字节数组。</param>
    /// <returns>将原始大端字节格式化得到的提交坐标。</returns>
    /// <exception cref="ArgumentException">数组长度不是 10 字节。</exception>
    public static SqlServerCdcLsnCoordinates FromBytes(byte[] lsnBytes)
    {
        ArgumentNullException.ThrowIfNull(lsnBytes);
        if (lsnBytes.Length != 10)
        {
            throw new ArgumentException("SQL Server LSN must be 10 bytes.", nameof(lsnBytes));
        }

        var segmentA = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(lsnBytes.AsSpan(0, 4));
        var segmentB = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(lsnBytes.AsSpan(4, 4));
        var segmentC = System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(lsnBytes.AsSpan(8, 2));
        return new SqlServerCdcLsnCoordinates(
            $"{segmentA:x8}:{segmentB:x8}:{segmentC:x4}");
    }

    internal static bool Covers(
        SqlServerCdcLsnCoordinates producerFence,
        SqlServerCdcLsnCoordinates connector) =>
        TryParseLsn(producerFence.CommitLsn, out var fence)
        && TryParseLsn(connector.CommitLsn, out var observed)
        // 同一提交LSN可包含多条变更；只有提交位置越过屏障，才能排除仍未读取的同事务后续记录。
        && observed.CompareTo(fence) > 0;

    private static bool TryParseLsn(string value, out SqlServerLsn parsed)
    {
        parsed = default;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var segments = value.Split(':');
        if (segments.Length != 3 || segments[0].Length != 8 || segments[1].Length != 8 || segments[2].Length != 4)
        {
            return false;
        }

        if (!uint.TryParse(segments[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var a)
            || !uint.TryParse(segments[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var b)
            || !uint.TryParse(segments[2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var c))
        {
            return false;
        }

        parsed = new SqlServerLsn(a, b, c);
        return true;
    }

    private readonly record struct SqlServerLsn(uint A, uint B, uint C) : IComparable<SqlServerLsn>
    {
        public int CompareTo(SqlServerLsn other)
        {
            var compare = A.CompareTo(other.A);
            if (compare != 0)
            {
                return compare;
            }

            compare = B.CompareTo(other.B);
            return compare != 0 ? compare : C.CompareTo(other.C);
        }
    }
}
