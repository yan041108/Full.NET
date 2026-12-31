SELECT json_build_object(
    'cluster', control.system_identifier::text,
    'database', db.datname,
    'databaseId', db.oid::text,
    'schema', ns.nspname,
    'schemaId', ns.oid::text
)::text
FROM pg_catalog.pg_database AS db
CROSS JOIN pg_catalog.pg_namespace AS ns
CROSS JOIN pg_catalog.pg_control_system() AS control
WHERE db.datname = current_database()
  AND ns.nspname = current_schema()
  AND NOT pg_catalog.pg_is_in_recovery()
