-- 流水号命令允许启用审批，保留原有状态、快照和补偿修订约束。
ALTER TABLE dbo.fn_serialnumbers_approval_cmd DROP CONSTRAINT IF EXISTS ck_fn_serialnumbers_approval_cmd_state;
ALTER TABLE dbo.fn_serialnumbers_approval_cmd WITH CHECK ADD CONSTRAINT ck_fn_serialnumbers_approval_cmd_state CHECK (
    Revision > 0 AND ScenarioKey IN ('serial_numbers.host_rule.update','serial_numbers.host_rule.disable','serial_numbers.host_rule.enable')
    AND ((StatusKey = 'cancelled' AND BeforeSnapshotJson IS NULL AND AppliedVersion IS NULL AND CompensatedVersion IS NULL)
      OR (StatusKey = 'applied' AND BeforeSnapshotJson IS NOT NULL AND AppliedVersion IS NOT NULL AND AppliedVersion > 0 AND CompensatedVersion IS NULL)
      OR (StatusKey = 'compensated' AND BeforeSnapshotJson IS NOT NULL AND AppliedVersion IS NOT NULL AND AppliedVersion > 0 AND CompensatedVersion IS NOT NULL AND CompensatedVersion > AppliedVersion))
);
GO
