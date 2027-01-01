-- 387：流水号启用审批，与 MySQL 同编号迁移保持状态和修订约束。
ALTER TABLE `fn_serialnumbers_approval_cmd` ADD CONSTRAINT ck_fn_serialnumbers_approval_cmd_state_v2 CHECK (
    Revision > 0 AND ScenarioKey IN ('serial_numbers.host_rule.update','serial_numbers.host_rule.disable','serial_numbers.host_rule.enable')
    AND ((StatusKey = 'cancelled' AND BeforeSnapshotJson IS NULL AND AppliedVersion IS NULL AND CompensatedVersion IS NULL)
      OR (StatusKey = 'applied' AND BeforeSnapshotJson IS NOT NULL AND AppliedVersion IS NOT NULL AND AppliedVersion > 0 AND CompensatedVersion IS NULL)
      OR (StatusKey = 'compensated' AND BeforeSnapshotJson IS NOT NULL AND AppliedVersion IS NOT NULL AND AppliedVersion > 0 AND CompensatedVersion IS NOT NULL AND CompensatedVersion > AppliedVersion))
);
ALTER TABLE `fn_serialnumbers_approval_cmd` DROP CHECK ck_fn_serialnumbers_approval_cmd_state;
