-- 435：待投递候选按发生时间和主键读取，并在覆盖索引中核对重试时间及租约。
CREATE INDEX IF NOT EXISTS IX_fn_outbox_message_ClaimOrder ON fn_outbox_message (ProcessedAtUtc, DeadLetteredAtUtc, OccurredAtUtc, Id, NextAttemptAtUtc, LockedUntilUtc);
