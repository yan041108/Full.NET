using System.Text.Json;
using System.Text.Json.Serialization;
using Full.NET.Modules.Points.Features;

namespace Full.NET.Modules.Points.Serialization;

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(OpenProgram))]
[JsonSerializable(typeof(ReferralAppealFundInput))]
[JsonSerializable(typeof(ReferralAppealFundDetail))]
[JsonSerializable(typeof(SubmitGrant))]
[JsonSerializable(typeof(SubmitAdjustment))]
[JsonSerializable(typeof(ProgramDecision))]
[JsonSerializable(typeof(ProgramSwitch))]
[JsonSerializable(typeof(ReviewRequest))]
[JsonSerializable(typeof(ProgramSummary[]))]
[JsonSerializable(typeof(Receipt))]
[JsonSerializable(typeof(ReviewItem[]))]
[JsonSerializable(typeof(CheckResult))]
[JsonSerializable(typeof(Wallet))]
[JsonSerializable(typeof(HistoricalWallet[]))]
[JsonSerializable(typeof(WalletEntry[]))]
[JsonSerializable(typeof(WalletBatch[]))]
internal sealed partial class PointsJsonContext : JsonSerializerContext;
