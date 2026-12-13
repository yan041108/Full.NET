package net.full.connect;

import java.util.Map;
import org.apache.kafka.connect.data.Schema;
import org.apache.kafka.connect.data.SchemaBuilder;
import org.apache.kafka.connect.data.Struct;
import org.apache.kafka.connect.errors.DataException;
import org.apache.kafka.connect.source.SourceRecord;

/** 不依赖 Broker 的过滤契约；真实双库 CDC 验收另行验证连接器链路。 */
public final class FullNetOutboxStreamFilterTest {
    private static final String SOURCE = "source.database.outbox";
    private static final Schema ROW = SchemaBuilder.struct().optional()
        .field("MessageType", Schema.STRING_SCHEMA).field("SchemaVersion", Schema.INT32_SCHEMA).build();
    private static final Schema ENVELOPE = SchemaBuilder.struct().field("after", ROW).build();

    public static void main(String[] args) {
        var filter = new FullNetOutboxStreamFilter<SourceRecord>();
        filter.configure(Map.of("source.topic", SOURCE, "event.type", "fullnet.order.changed", "schema.version", 1,
            "heartbeat.source.topic", "source.database.fn_messaging_cdc_heartbeat"));
        var accepted = event("fullnet.order.changed", 1);
        require(filter.apply(accepted) == accepted, "指定事件必须保留");
        require(filter.apply(event("fullnet.order.changed", 2)) == null, "不同版本必须过滤");
        require(filter.apply(event("fullnet.other.changed", 1)) == null, "不同类型必须过滤");
        for (var upper : new boolean[] { true, false }) {
            String type = upper ? "MESSAGETYPE" : "messagetype";
            String version = upper ? "SCHEMAVERSION" : "schemaversion";
            Schema rowSchema = SchemaBuilder.struct().field(type, Schema.STRING_SCHEMA)
                .field(version, Schema.INT64_SCHEMA).build();
            Schema envelopeSchema = SchemaBuilder.struct().field("after", rowSchema).build();
            var row = new Struct(rowSchema).put(type, "fullnet.order.changed").put(version, 1L);
            var record = new SourceRecord(Map.of(), Map.of(), SOURCE, envelopeSchema, new Struct(envelopeSchema).put("after", row));
            require(filter.apply(record) == record, "大小写折叠后的列名仍应命中");
            row.put(version, 2L);
            require(filter.apply(record) == null, "折叠列名不能绕过版本过滤");
        }
        var heartbeat = new SourceRecord(Map.of(), Map.of(), "heartbeat", Schema.STRING_SCHEMA, "heartbeat");
        require(filter.apply(heartbeat) == heartbeat, "心跳必须原样保留");
        var heartbeatRow = new SourceRecord(Map.of(), Map.of(), "source.database.fn_messaging_cdc_heartbeat", Schema.STRING_SCHEMA, "row");
        require(filter.apply(heartbeatRow) == null, "心跳表原始记录不得进入 EventRouter");
        var deletion = new SourceRecord(Map.of(), Map.of(), SOURCE, ENVELOPE, new Struct(ENVELOPE).put("after", null));
        require(filter.apply(deletion) == deletion, "异常源操作由后续 EventRouter 处理");
        var invalid = new SourceRecord(Map.of(), Map.of(), SOURCE, Schema.STRING_SCHEMA, "invalid");
        try { filter.apply(invalid); throw new AssertionError("源记录格式错误必须失败关闭"); }
        catch (DataException expected) { }
        filter.close();
        System.out.println("FullNetOutboxStreamFilterTest passed");
    }

    private static SourceRecord event(String type, int version) {
        var row = new Struct(ROW).put("MessageType", type).put("SchemaVersion", version);
        return new SourceRecord(Map.of(), Map.of(), SOURCE, ENVELOPE, new Struct(ENVELOPE).put("after", row));
    }
    private static void require(boolean condition, String message) { if (!condition) throw new AssertionError(message); }
}
