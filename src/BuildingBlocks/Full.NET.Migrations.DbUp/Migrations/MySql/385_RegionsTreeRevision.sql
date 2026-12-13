-- Host 行政区域树共享一个版本，空树也能在事务内检测并发新增。重跑时不得重置版本。
CREATE TABLE IF NOT EXISTS fn_regions_tree_revision (
    Id BINARY(16) NOT NULL COMMENT '逻辑主键',
    Revision bigint NOT NULL COMMENT '已提交的区域树版本',
    CONSTRAINT PK_fn_regions_tree_revision PRIMARY KEY (Id),
    CONSTRAINT CK_fn_regions_tree_revision_Singleton CHECK (Id = X'01a26c60cd3b7ea6bd21e6d0253122b3' AND Revision > 0)
) COMMENT='行政区域树写入版本' ENGINE=InnoDB;
INSERT INTO fn_regions_tree_revision (Id, Revision)
SELECT UUID_TO_BIN('01a26c60-cd3b-7ea6-bd21-e6d0253122b3', 0), 1
WHERE NOT EXISTS (SELECT 1 FROM fn_regions_tree_revision);
