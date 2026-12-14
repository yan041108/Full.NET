// 仅在 Native AOT 编译时为本模块启用 Dapper 源生成，并注册 Guid 和 UTC 时间的静态映射。
#if FULLNET_AOT_COMPILE
global using Dapper;

[module: DapperAot]
[module: TypeHandler(typeof(Guid), typeof(Full.NET.Data.Dapper.AssignedGuidAotTypeHandler))]
[module: TypeHandler(typeof(DateTimeOffset), typeof(Full.NET.Data.Dapper.UtcDateTimeOffsetAotTypeHandler))]
#endif
