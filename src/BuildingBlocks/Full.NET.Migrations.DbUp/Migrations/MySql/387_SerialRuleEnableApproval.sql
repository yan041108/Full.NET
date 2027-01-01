-- 流水号命令允许启用审批，保留原有状态、快照和补偿修订约束。
DROP PROCEDURE IF EXISTS fn_serialnumbers_enable_approval;
DELIMITER $$
CREATE PROCEDURE fn_serialnumbers_enable_approval()
BEGIN
 IF EXISTS (SELECT 1 FROM information_schema.TABLE_CONSTRAINTS WHERE CONSTRAINT_SCHEMA=DATABASE() AND TABLE_NAME='fn_serialnumbers_approval_cmd' AND CONSTRAINT_NAME='ck_fn_serialnumbers_approval_cmd_state') THEN
  ALTER TABLE fn_serialnumbers_approval_cmd DROP CHECK ck_fn_serialnumbers_approval_cmd_state;
 END IF;
 ALTER TABLE fn_serialnumbers_approval_cmd ADD CONSTRAINT ck_fn_serialnumbers_approval_cmd_state CHECK (
    Revision > 0 AND ScenarioKey IN ('serial_numbers.host_rule.update','serial_numbers.host_rule.disable','serial_numbers.host_rule.enable')
    AND ((StatusKey = 'cancelled' AND BeforeSnapshotJson IS NULL AND AppliedVersion IS NULL AND CompensatedVersion IS NULL)
      OR (StatusKey = 'applied' AND BeforeSnapshotJson IS NOT NULL AND AppliedVersion IS NOT NULL AND AppliedVersion > 0 AND CompensatedVersion IS NULL)
      OR (StatusKey = 'compensated' AND BeforeSnapshotJson IS NOT NULL AND AppliedVersion IS NOT NULL AND AppliedVersion > 0 AND CompensatedVersion IS NOT NULL AND CompensatedVersion > AppliedVersion))
);
END$$
DELIMITER ;
CALL fn_serialnumbers_enable_approval();
DROP PROCEDURE IF EXISTS fn_serialnumbers_enable_approval;
