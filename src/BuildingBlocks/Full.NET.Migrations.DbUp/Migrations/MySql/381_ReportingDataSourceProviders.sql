-- 扩展报表数据源提供程序白名单。
ALTER TABLE fn_reporting_data_source DROP CHECK CK_fn_reporting_data_source_ProviderKey,
    ADD CONSTRAINT CK_fn_reporting_data_source_ProviderKey CHECK (ProviderKey IN ('sql_server','mysql','postgresql','oracle'));
