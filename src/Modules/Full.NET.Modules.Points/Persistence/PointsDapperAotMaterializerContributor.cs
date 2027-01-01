#if FULLNET_AOT_COMPILE
using Full.NET.Data.Dapper;

namespace Full.NET.Modules.Points.Persistence;

/// <summary>显式映射固定投影，避免原生运行时反射构造账本记录。</summary>
internal sealed class PointsDapperAotMaterializerContributor : IDapperAotMaterializerContributor
{
    public void RegisterMaterializers(DapperAotMaterializerRegistrar registrar)
    {
        registrar.Register<ReferralBudgetTotals>(reader => new()
        {
            Inviter = AotDataReaderExtensions.ReadInt64(reader, 0),
            Recipient = AotDataReaderExtensions.ReadInt64(reader, 1),
            Conflicts = AotDataReaderExtensions.ReadInt64(reader, 2)
        });
        registrar.Register<ReferralQuota>(reader => new()
        {
            Daily = AotDataReaderExtensions.ReadInt64(reader, 0),
            Monthly = AotDataReaderExtensions.ReadInt64(reader, 1)
        });
        registrar.Register<ReferralAppealFundRow>(reader => new(AotDataReaderExtensions.ReadInt64(reader, 0),
            AotDataReaderExtensions.ReadInt64(reader, 1)));
        registrar.Register<ReferralAppealPaymentRow>(reader => new(reader.GetGuid(0), reader.GetGuid(1),
            AotDataReaderExtensions.ReadInt32(reader, 2), AotDataReaderExtensions.ReadInt32(reader, 3),
            AotDataReaderExtensions.ReadInt32(reader, 4), AotDataReaderExtensions.ReadInt32(reader, 5), reader.GetString(6),
            AotDataReaderExtensions.ReadNullableDateTimeOffset(reader, 7)));
        registrar.Register<ReferralInstallmentTotals>(reader => new()
        {
            InviterIssued = AotDataReaderExtensions.ReadInt64(reader, 0),
            RecipientIssued = AotDataReaderExtensions.ReadInt64(reader, 1)
        });
        registrar.Register<ReferralInstallmentRow>(reader => new(AotDataReaderExtensions.ReadInt32(reader, 0),
            AotDataReaderExtensions.ReadInt32(reader, 1), AotDataReaderExtensions.ReadDateTimeOffset(reader, 2)));
        registrar.Register<ReferralSettlementRow>(reader => new(AotDataReaderExtensions.ReadInt32(reader, 0),
            AotDataReaderExtensions.ReadInt64(reader, 1), AotDataReaderExtensions.ReadInt64(reader, 2),
            AotDataReaderExtensions.ReadDateTimeOffset(reader, 3), AotDataReaderExtensions.ReadDateTimeOffset(reader, 4)));
        registrar.Register<CampaignSpendRow>(reader => new()
        {
            Reserved = AotDataReaderExtensions.ReadInt64(reader, 0),
            Issued = AotDataReaderExtensions.ReadInt64(reader, 1),
            Conflicts = AotDataReaderExtensions.ReadInt64(reader, 2)
        });
        registrar.Register<ProgramRow>(reader => new(
            reader.GetGuid(0),
            reader.GetGuid(1),
            reader.GetString(2),
            reader.GetGuid(3),
            reader.GetGuid(4),
            reader.GetGuid(5),
            AotDataReaderExtensions.ReadNullableGuid(reader, 6),
            AotDataReaderExtensions.ReadInt64(reader, 7),
            AotDataReaderExtensions.ReadInt64(reader, 8),
            AotDataReaderExtensions.ReadInt64(reader, 9),
            AotDataReaderExtensions.ReadInt32(reader, 10),
            reader.GetString(11),
            AotDataReaderExtensions.ReadInt32(reader, 12),
            AotDataReaderExtensions.ReadInt32(reader, 13),
            AotDataReaderExtensions.ReadDateTimeOffset(reader, 14)));
        registrar.Register<AccountRow>(reader => new(
            reader.GetGuid(0),
            reader.GetGuid(1),
            reader.GetString(2),
            reader.GetGuid(3),
            reader.GetGuid(4),
            AotDataReaderExtensions.ReadInt64(reader, 5),
            AotDataReaderExtensions.ReadInt64(reader, 6),
            AotDataReaderExtensions.ReadInt64(reader, 7),
            AotDataReaderExtensions.ReadInt32(reader, 8),
            AotDataReaderExtensions.ReadInt32(reader, 9),
            AotDataReaderExtensions.ReadInt64(reader, 10)));
        registrar.Register<RequestRow>(reader => new(
            reader.GetGuid(0),
            reader.GetGuid(1),
            reader.GetString(2),
            reader.GetGuid(3),
            reader.GetGuid(4),
            reader.GetGuid(5),
            reader.GetString(6),
            AotDataReaderExtensions.ReadNullableGuid(reader, 7),
            AotDataReaderExtensions.ReadInt64(reader, 8),
            reader.GetString(9),
            reader.GetGuid(10),
            AotDataReaderExtensions.ReadNullableGuid(reader, 11),
            reader.GetString(12),
            AotDataReaderExtensions.ReadInt32(reader, 13),
            AotDataReaderExtensions.ReadDateTimeOffset(reader, 14),
            AotDataReaderExtensions.ReadNullableDateTimeOffset(reader, 15)));
        registrar.Register<BatchRow>(reader => new(
            reader.GetGuid(0),
            reader.GetGuid(1),
            reader.GetString(2),
            reader.GetGuid(3),
            reader.GetGuid(4),
            reader.GetGuid(5),
            AotDataReaderExtensions.ReadInt64(reader, 6),
            AotDataReaderExtensions.ReadDateTimeOffset(reader, 7)));
        registrar.Register<LedgerRow>(reader => new(
            reader.GetGuid(0),
            reader.GetGuid(1),
            reader.GetString(2),
            reader.GetGuid(3),
            reader.GetGuid(4),
            reader.GetGuid(5),
            AotDataReaderExtensions.ReadInt64(reader, 6),
            reader.GetGuid(7),
            AotDataReaderExtensions.ReadNullableGuid(reader, 8),
            reader.GetString(9),
            AotDataReaderExtensions.ReadInt64(reader, 10),
            AotDataReaderExtensions.ReadInt64(reader, 11),
            AotDataReaderExtensions.ReadDateTimeOffset(reader, 12),
            AotDataReaderExtensions.ReadInt64(reader, 13),
            AotDataReaderExtensions.ReadInt64(reader, 14),
            reader.IsDBNull(15) ? 0 : AotDataReaderExtensions.ReadInt64(reader, 15)));
        registrar.Register<SpentRow>(reader => new()
        {
            HoldId = reader.GetGuid(0), Amount = AotDataReaderExtensions.ReadInt64(reader, 1)
        });
        registrar.Register<DebtRow>(reader => new()
        {
            BatchId = reader.GetGuid(0), HoldId = reader.GetGuid(1), ReversalId = reader.GetGuid(2),
            Amount = AotDataReaderExtensions.ReadInt64(reader, 3)
        });
        registrar.Register<OffsetRow>(reader => new()
        {
            BatchId = reader.GetGuid(0), ReversalId = reader.GetGuid(1), OffsetBatchId = reader.GetGuid(2),
            ExpiresAtUtc = AotDataReaderExtensions.ReadDateTimeOffset(reader, 3),
            Amount = AotDataReaderExtensions.ReadInt64(reader, 4)
        });
        registrar.Register<HoldRow>(reader => new(
            reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2), reader.GetGuid(3),
            reader.GetGuid(4), reader.GetGuid(5), AotDataReaderExtensions.ReadInt64(reader, 6),
            reader.GetString(7), AotDataReaderExtensions.ReadDateTimeOffset(reader, 8)));
        registrar.Register<AllocationRow>(reader => new(
            reader.GetGuid(0), AotDataReaderExtensions.ReadInt64(reader, 1),
            AotDataReaderExtensions.ReadInt64(reader, 2), AotDataReaderExtensions.ReadDateTimeOffset(reader, 3)));
        registrar.Register<ProofRow>(reader => new(reader.GetGuid(0), reader.GetString(1)));
        registrar.Register<ItemRefundRow>(reader => new(reader.GetGuid(0), reader.GetGuid(1)));
        registrar.Register<RefundedItemPart>(reader => new()
        {
            BatchId = reader.GetGuid(0), Amount = AotDataReaderExtensions.ReadInt64(reader, 1)
        });
    }
}
#endif
