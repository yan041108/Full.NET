#if FULLNET_AOT_COMPILE
using Full.NET.Data.Dapper;
using Full.NET.Modules.Points.Contracts;

namespace Full.NET.Modules.Growth.Persistence;

/// <summary>所有签到查询使用同一固定投影，原生运行时不反射发现构造函数。</summary>
internal sealed class GrowthDapperAotMaterializerContributor : IDapperAotMaterializerContributor
{
    public void RegisterMaterializers(DapperAotMaterializerRegistrar registrar)
    {
        registrar.Register<ContributionRow>(reader => new(reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2),
            reader.GetGuid(3), reader.GetGuid(4), reader.GetGuid(5), reader.GetString(6), reader.GetGuid(7),
            AotDataReaderExtensions.ReadNullableGuid(reader, 8), AotDataReaderExtensions.ReadInt32(reader, 9),
            AotDataReaderExtensions.ReadInt32(reader, 10), AotDataReaderExtensions.ReadInt32(reader, 11), reader.GetString(12),
            AotDataReaderExtensions.ReadNullableGuid(reader, 13), AotDataReaderExtensions.ReadDateTimeOffset(reader, 14),
            AotDataReaderExtensions.ReadNullableDateTimeOffset(reader, 15)));
        registrar.Register<ReferralProgressRow>(reader => new(AotDataReaderExtensions.ReadDateTimeOffset(reader, 0),
            AotDataReaderExtensions.ReadInt32(reader, 1), AotDataReaderExtensions.ReadInt32(reader, 2)));
        registrar.Register<ReferralInstallmentSeal>(reader => new(AotDataReaderExtensions.ReadInt32(reader, 0),
            AotDataReaderExtensions.ReadInt32(reader, 1), AotDataReaderExtensions.ReadDateTimeOffset(reader, 2)));
        registrar.Register<ReferralReviewRow>(reader => new(reader.GetString(0),
            AotDataReaderExtensions.ReadNullableGuid(reader, 1), AotDataReaderExtensions.ReadNullableString(reader, 2),
            AotDataReaderExtensions.ReadNullableDateTimeOffset(reader, 3), AotDataReaderExtensions.ReadNullableGuid(reader, 4),
            AotDataReaderExtensions.ReadNullableString(reader, 5), AotDataReaderExtensions.ReadNullableDateTimeOffset(reader, 6)));
        registrar.Register<ReferralAppealRow>(reader => new(reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2),
            reader.GetString(3), AotDataReaderExtensions.ReadDateTimeOffset(reader, 4), reader.GetString(5),
            AotDataReaderExtensions.ReadNullableGuid(reader, 6), AotDataReaderExtensions.ReadNullableString(reader, 7),
            AotDataReaderExtensions.ReadNullableDateTimeOffset(reader, 8),
            AotDataReaderExtensions.ReadInt32(reader, 9), AotDataReaderExtensions.ReadInt32(reader, 10)));
        registrar.Register<ReferralObservationBinding>(reader => new(reader.GetGuid(0), reader.GetGuid(1),
            reader.GetGuid(2), AotDataReaderExtensions.ReadInt32(reader, 3),
            AotDataReaderExtensions.ReadDateTimeOffset(reader, 4), AotDataReaderExtensions.ReadDateTimeOffset(reader, 5),
            AotDataReaderExtensions.ReadInt64(reader, 6), AotDataReaderExtensions.ReadInt64(reader, 7)));
        registrar.Register<VerifiedReferralObservation>(reader => new(AotDataReaderExtensions.ReadInt32(reader, 0),
            AotDataReaderExtensions.ReadInt32(reader, 1), AotDataReaderExtensions.ReadInt32(reader, 2),
            AotDataReaderExtensions.ReadInt32(reader, 3), AotDataReaderExtensions.ReadInt32(reader, 4),
            AotDataReaderExtensions.ReadDateTimeOffset(reader, 5)));
        registrar.Register<ReferralChannelTotals>(reader => new()
        {
            ChannelNo = AotDataReaderExtensions.ReadInt32(reader, 0),
            Captured = AotDataReaderExtensions.ReadInt64(reader, 1),
            Attributed = AotDataReaderExtensions.ReadInt64(reader, 2),
            Requested = AotDataReaderExtensions.ReadInt64(reader, 3)
        });
        registrar.Register<ReferralCommitment>(reader => new(reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2),
            reader.GetGuid(3), reader.GetGuid(4), reader.GetGuid(5), reader.GetGuid(6), reader.GetGuid(7),
            AotDataReaderExtensions.ReadInt32(reader, 8), AotDataReaderExtensions.ReadInt32(reader, 9),
            AotDataReaderExtensions.ReadDateTimeOffset(reader, 10), AotDataReaderExtensions.ReadInt64(reader, 11),
            AotDataReaderExtensions.ReadInt64(reader, 12), AotDataReaderExtensions.ReadInt64(reader, 13),
            AotDataReaderExtensions.ReadInt64(reader, 14)));
        registrar.Register<ReferralSourceRow>(reader => new(reader.GetGuid(0), reader.GetGuid(1),
            AotDataReaderExtensions.ReadDateTimeOffset(reader, 2), AotDataReaderExtensions.ReadDateTimeOffset(reader, 3),
            AotDataReaderExtensions.ReadNullableGuid(reader, 4), AotDataReaderExtensions.ReadNullableGuid(reader, 5),
            AotDataReaderExtensions.ReadNullableDateTimeOffset(reader, 6)));
        registrar.Register<ReferralAttributionRow>(reader => new(reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2),
            reader.GetGuid(3), AotDataReaderExtensions.ReadDateTimeOffset(reader, 4), AotDataReaderExtensions.ReadInt32(reader, 5),
            AotDataReaderExtensions.ReadNullableGuid(reader, 6), reader.IsDBNull(7) ? null : AotDataReaderExtensions.ReadInt32(reader, 7),
            AotDataReaderExtensions.ReadNullableDateTimeOffset(reader, 8)));
        registrar.Register<ReferralLookup>(reader => new(reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2),
            AotDataReaderExtensions.ReadInt32(reader, 3), AotDataReaderExtensions.ReadInt32(reader, 4)));
        registrar.Register<ReferralLinkRow>(reader => new(reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2),
            AotDataReaderExtensions.ReadInt32(reader, 3), AotDataReaderExtensions.ReadInt32(reader, 4),
            AotDataReaderExtensions.ReadInt32(reader, 5), reader.GetGuid(6), reader.GetString(7),
            AotDataReaderExtensions.ReadDateTimeOffset(reader, 8), AotDataReaderExtensions.ReadDateTimeOffset(reader, 9),
            AotDataReaderExtensions.ReadNullableDateTimeOffset(reader, 10)));
        registrar.Register<PromoterRow>(reader => new(reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2),
            reader.GetGuid(3), AotDataReaderExtensions.ReadInt32(reader, 4), AotDataReaderExtensions.ReadInt32(reader, 5),
            AotDataReaderExtensions.ReadInt32(reader, 6), reader.GetString(7), AotDataReaderExtensions.ReadInt32(reader, 8),
            AotDataReaderExtensions.ReadDateTimeOffset(reader, 9)));
        registrar.Register<PromoterDecisionRow>(reader => new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2)));
        registrar.Register<PromoterActionItem>(reader => new(AotDataReaderExtensions.ReadInt32(reader, 0),
            reader.GetString(1), reader.GetString(2), AotDataReaderExtensions.ReadDateTimeOffset(reader, 3)));
        registrar.Register<MyRewardRow>(reader => new()
        {
            Id = reader.GetGuid(0),
            ProgramId = reader.GetGuid(1),
            ActivityDate = AotDataReaderExtensions.ReadInt32(reader, 2),
            Amount = AotDataReaderExtensions.ReadInt32(reader, 3),
            Status = reader.GetString(4),
            RuleVersion = AotDataReaderExtensions.ReadInt32(reader, 5)
        });
        registrar.Register<GateRow>(reader => new(AotDataReaderExtensions.ReadInt32(reader, 0)));
        registrar.Register<RewardSummary>(reader => new(reader.GetGuid(0),
            AotDataReaderExtensions.ReadInt32(reader, 1), AotDataReaderExtensions.ReadInt32(reader, 2),
            AotDataReaderExtensions.ReadDateTimeOffset(reader, 3)));
        registrar.Register<RecoveryRecord>(reader => new(AotDataReaderExtensions.ReadInt32(reader, 0),
            reader.GetString(1), reader.GetGuid(2), AotDataReaderExtensions.ReadDateTimeOffset(reader, 3),
            reader.GetString(4), reader.GetString(5), AotDataReaderExtensions.ReadNullableGuid(reader, 6)));
        registrar.Register<RecoveryStep>(reader => new(AotDataReaderExtensions.ReadInt32(reader, 0),
            reader.GetString(1), reader.GetGuid(2), AotDataReaderExtensions.ReadDateTimeOffset(reader, 3)));
        registrar.Register<LoginEntryRow>(reader => new(reader.GetGuid(0), reader.GetGuid(1),
            reader.GetString(2), reader.GetGuid(3), reader.GetGuid(4), reader.GetGuid(5),
            AotDataReaderExtensions.ReadInt32(reader, 6), AotDataReaderExtensions.ReadInt32(reader, 7),
            AotDataReaderExtensions.ReadInt32(reader, 8), AotDataReaderExtensions.ReadDateTimeOffset(reader, 9),
            AotDataReaderExtensions.ReadDateTimeOffset(reader, 10)));
        registrar.Register<CheckinRow>(reader => new(
            reader.GetGuid(0),
            reader.GetGuid(1),
            reader.GetString(2),
            reader.GetGuid(3),
            reader.GetGuid(4),
            reader.GetGuid(5),
            AotDataReaderExtensions.ReadInt32(reader, 6),
            reader.GetString(7),
            AotDataReaderExtensions.ReadInt32(reader, 8),
            AotDataReaderExtensions.ReadInt32(reader, 9),
            AotDataReaderExtensions.ReadInt32(reader, 10),
            reader.GetString(11),
            AotDataReaderExtensions.ReadNullableGuid(reader, 12),
            AotDataReaderExtensions.ReadDateTimeOffset(reader, 13)));
        registrar.Register<CampaignRow>(reader => new(
            reader.GetGuid(0),
            reader.GetGuid(1),
            reader.GetString(2),
            reader.GetGuid(3),
            reader.GetGuid(4),
            reader.GetGuid(5),
            AotDataReaderExtensions.ReadInt32(reader, 6),
            AotDataReaderExtensions.ReadInt32(reader, 7),
            AotDataReaderExtensions.ReadInt32(reader, 8),
            reader.GetString(9),
            reader.IsDBNull(10) ? null : reader.GetString(10),
            reader.IsDBNull(11) ? null : reader.GetGuid(11),
            AotDataReaderExtensions.ReadNullableGuid(reader, 12),
            reader.IsDBNull(13) ? null : reader.GetString(13),
            AotDataReaderExtensions.ReadDateTimeOffset(reader, 14),
            AotDataReaderExtensions.ReadDateTimeOffset(reader, 15),
            AotDataReaderExtensions.ReadInt32(reader, 16),
            AotDataReaderExtensions.ReadInt32(reader, 17),
            reader.GetString(18),
            reader.GetGuid(19),
            AotDataReaderExtensions.ReadDateTimeOffset(reader, 20),
            AotDataReaderExtensions.ReadInt64(reader, 21),
            AotDataReaderExtensions.ReadInt64(reader, 22),
            AotDataReaderExtensions.ReadInt64(reader, 23),
            reader.IsDBNull(24) ? null : AotDataReaderExtensions.ReadDateTimeOffset(reader, 24),
            reader.IsDBNull(25) ? null : reader.GetGuid(25),
            reader.IsDBNull(26) ? null : AotDataReaderExtensions.ReadDateTimeOffset(reader, 26),
            reader.IsDBNull(27) ? null : reader.GetGuid(27),
            reader.IsDBNull(28) ? null : AotDataReaderExtensions.ReadDateTimeOffset(reader, 28),
            reader.IsDBNull(29) ? null : reader.GetGuid(29),
            reader.IsDBNull(30) ? null : AotDataReaderExtensions.ReadDateTimeOffset(reader, 30),
            AotDataReaderExtensions.ReadInt64(reader, 31),
            reader.IsDBNull(32) ? null : reader.GetString(32),
            reader.GetString(33)));
        registrar.Register<MergeCaseRow>(reader => new(reader.GetGuid(0),
            AotDataReaderExtensions.ReadInt32(reader, 1), reader.GetString(2),
            AotDataReaderExtensions.ReadDateTimeOffset(reader, 3), AotDataReaderExtensions.ReadNullableGuid(reader, 4),
            reader.IsDBNull(5) ? null : AotDataReaderExtensions.ReadDateTimeOffset(reader, 5)));
        registrar.Register<ActivationIdentity>(reader => new(reader.GetGuid(0), reader.GetGuid(1),
            AotDataReaderExtensions.ReadNullableGuid(reader, 2)));
        registrar.Register<ActivationRow>(reader => new(
            reader.GetGuid(0),
            reader.GetGuid(1),
            reader.GetString(2),
            reader.GetGuid(3),
            reader.GetGuid(4),
            reader.GetGuid(5),
            reader.GetGuid(6),
            AotDataReaderExtensions.ReadInt32(reader, 7),
            AotDataReaderExtensions.ReadInt32(reader, 8),
            reader.GetString(9),
            AotDataReaderExtensions.ReadInt32(reader, 10),
            AotDataReaderExtensions.ReadInt32(reader, 11),
            reader.GetString(12),
            AotDataReaderExtensions.ReadNullableGuid(reader, 13),
            AotDataReaderExtensions.ReadDateTimeOffset(reader, 14),
            AotDataReaderExtensions.ReadDateTimeOffset(reader, 15)));
        registrar.Register<DailyTaskRow>(reader => new(
            reader.GetGuid(0),
            reader.GetGuid(1),
            reader.GetString(2),
            reader.GetGuid(3),
            reader.GetGuid(4),
            reader.GetString(5),
            reader.GetGuid(6),
            AotDataReaderExtensions.ReadInt32(reader, 7),
            AotDataReaderExtensions.ReadInt32(reader, 8),
            reader.GetString(9),
            AotDataReaderExtensions.ReadInt32(reader, 10),
            AotDataReaderExtensions.ReadInt32(reader, 11),
            reader.GetString(12),
            AotDataReaderExtensions.ReadNullableGuid(reader, 13),
            AotDataReaderExtensions.ReadDateTimeOffset(reader, 14),
            AotDataReaderExtensions.ReadDateTimeOffset(reader, 15)));
    }
}
#endif
