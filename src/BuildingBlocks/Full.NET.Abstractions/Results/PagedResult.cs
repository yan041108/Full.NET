namespace Full.NET.Abstractions.Results;

/// <summary>
/// 表示分页查询的结果载体，包含当前页数据及用于分页计算的元数据。
/// </summary>
/// <remarks>
/// <see cref="Total"/> 为全部匹配记录数，用于计算总页数；
/// <see cref="Items"/> 仅包含当前页的数据子集，且基于 1-based 页码约定。
/// </remarks>
/// <typeparam name="T">分页项的元素类型。</typeparam>
/// <param name="Items">当前页的数据项；没有数据时使用空集合，不使用 <see langword="null"/>。</param>
/// <param name="Page">当前页码，从 1 开始。</param>
/// <param name="PageSize">每页记录数，应为正整数。</param>
/// <param name="Total">全部匹配的记录数，不限于当前页。</param>
public sealed record PagedResult<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    long Total);
