namespace Full.NET.Data.Abstractions;

/// <summary>在当前工作单元内将普通数据库请求纳入批处理上限，不授予任何预留额度。</summary>
public interface IDatabaseBulkWorkload
{
    /// <summary>嵌套作用域逐层恢复，须在开启业务事务或首次租用连接前进入。</summary>
    IDisposable EnterBulk();
}
