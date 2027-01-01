-- PostgreSql 保持冻结基线的收件人索引。独立实例丢失该索引时补建，未取得本库实测前不改变键方向。
CREATE INDEX IF NOT EXISTS IX_fn_notifications_inbox_message_RecipientCreatedAtUtc ON fn_notifications_inbox_message (RecipientUserId, CreatedAtUtc, Id);
