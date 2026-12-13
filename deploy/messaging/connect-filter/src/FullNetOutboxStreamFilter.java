package net.full.connect;

import java.util.Map;
import org.apache.kafka.common.config.AbstractConfig;
import org.apache.kafka.common.config.ConfigDef;
import org.apache.kafka.connect.connector.ConnectRecord;
import org.apache.kafka.connect.data.Struct;
import org.apache.kafka.connect.errors.DataException;
import org.apache.kafka.connect.transforms.Transformation;

/** 在 EventRouter 前按原始行的事件类型和版本过滤，避免同表其它流进入目标 Topic。 */
public final class FullNetOutboxStreamFilter<R extends ConnectRecord<R>> implements Transformation<R> {
    private static final ConfigDef CONFIG = new ConfigDef()
        .define("source.topic", ConfigDef.Type.STRING, ConfigDef.Importance.HIGH, "Captured outbox source topic")
        .define("heartbeat.source.topic", ConfigDef.Type.STRING, "", ConfigDef.Importance.LOW, "Raw heartbeat table topic")
        .define("event.type", ConfigDef.Type.STRING, ConfigDef.Importance.HIGH, "Exact event type")
        .define("schema.version", ConfigDef.Type.INT, ConfigDef.NO_DEFAULT_VALUE, ConfigDef.Range.atLeast(1), ConfigDef.Importance.HIGH, "Exact schema version");
    private String sourceTopic;
    private String heartbeatSourceTopic;
    private String eventType;
    private int schemaVersion;

    @Override public void configure(Map<String, ?> properties) {
        var config = new AbstractConfig(CONFIG, properties);
        sourceTopic = config.getString("source.topic");
        heartbeatSourceTopic = config.getString("heartbeat.source.topic");
        eventType = config.getString("event.type");
        schemaVersion = config.getInt("schema.version");
        if (sourceTopic.isBlank() || eventType.isBlank()) throw new DataException("Source topic and event type are required.");
    }

    @Override public R apply(R record) {
        // PostgreSQL 必须处理心跳表的提交以推进位点。仅屏蔽该表的原始记录，保留 Connect 心跳。
        if (!heartbeatSourceTopic.isEmpty() && heartbeatSourceTopic.equals(record.topic())) return null;
        // 其它控制记录不属于捕获表，原样交给后续处理。
        if (!sourceTopic.equals(record.topic()) || record.value() == null) return record;
        if (!(record.value() instanceof Struct envelope) || envelope.schema().field("after") == null)
            throw new DataException("Captured outbox event has no structured after image.");
        Object value = envelope.get("after");
        // 无 after 的记录由后续 EventRouter 按其操作类型处理。
        if (value == null) return record;
        if (!(value instanceof Struct row)) throw new DataException("Captured row must be structured.");
        // PostgreSQL 和 Oracle 对未引用的列名采用不同大小写。拒绝缺列和大小写重名。
        Object type = row.get(uniqueField(row, "MessageType"));
        Object version = row.get(uniqueField(row, "SchemaVersion"));
        if (!(type instanceof String name) || !(version instanceof Integer || version instanceof Long))
            throw new DataException("Captured outbox event has invalid stream identity.");
        long number = ((Number) version).longValue();
        if (number < 1 || number > Integer.MAX_VALUE) throw new DataException("Invalid schema version.");
        return eventType.equals(name) && schemaVersion == number ? record : null;
    }

    private static String uniqueField(Struct row, String name) {
        String result = null;
        for (var field : row.schema().fields()) {
            if (!name.equalsIgnoreCase(field.name())) continue;
            if (result != null) throw new DataException("Ambiguous stream identity.");
            result = field.name();
        }
        if (result == null) throw new DataException("Captured outbox event lacks stream identity.");
        return result;
    }

    @Override public ConfigDef config() { return CONFIG; }
    @Override public void close() { }
}
