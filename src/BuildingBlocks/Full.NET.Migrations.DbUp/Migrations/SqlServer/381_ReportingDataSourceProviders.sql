-- 扩展报表数据源提供程序白名单。
ALTER TABLE dbo.fn_reporting_data_source DROP CONSTRAINT CK_fn_reporting_data_source_ProviderKey;
ALTER TABLE dbo.fn_reporting_data_source ADD CONSTRAINT CK_fn_reporting_data_source_ProviderKey CHECK (ProviderKey IN ('sql_server','mysql','postgresql','oracle'));
