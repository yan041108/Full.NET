-- Host 行政区域树共享一个版本，空树也能在事务内检测并发新增。重跑时不得重置版本。
IF OBJECT_ID(N'dbo.fn_regions_tree_revision', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.fn_regions_tree_revision (
        Id uniqueidentifier NOT NULL,
        Revision bigint NOT NULL,
        CONSTRAINT PK_fn_regions_tree_revision PRIMARY KEY CLUSTERED (Id),
        CONSTRAINT CK_fn_regions_tree_revision_Singleton CHECK (Id = '01a26c60-cd3b-7ea6-bd21-e6d0253122b3' AND Revision > 0)
    );
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'行政区域树写入版本', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_regions_tree_revision';
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'逻辑主键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_regions_tree_revision', @level2type=N'COLUMN', @level2name=N'Id';
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'已提交的区域树版本', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_regions_tree_revision', @level2type=N'COLUMN', @level2name=N'Revision';
END;
INSERT INTO dbo.fn_regions_tree_revision (Id, Revision)
SELECT '01a26c60-cd3b-7ea6-bd21-e6d0253122b3', 1
WHERE NOT EXISTS (SELECT 1 FROM dbo.fn_regions_tree_revision);
