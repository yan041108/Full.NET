-- 行政区域树写入版本，重跑时保留当前版本。
CREATE TABLE IF NOT EXISTS fn_regions_tree_revision (
    Id RAW(16) NOT NULL,
    Revision NUMBER(19) NOT NULL,
    CONSTRAINT PK_fn_regions_tree_revision PRIMARY KEY (Id),
    CONSTRAINT CK_fn_regions_tree_revision_Singleton CHECK (Id = HEXTORAW('01a26c60cd3b7ea6bd21e6d0253122b3') AND Revision > 0)
);
COMMENT ON TABLE fn_regions_tree_revision IS '行政区域树写入版本';
COMMENT ON COLUMN fn_regions_tree_revision.Id IS '逻辑主键';
COMMENT ON COLUMN fn_regions_tree_revision.Revision IS '已提交的区域树版本';
INSERT INTO fn_regions_tree_revision (Id, Revision)
SELECT HEXTORAW('01a26c60cd3b7ea6bd21e6d0253122b3'), 1
WHERE NOT EXISTS (SELECT 1 FROM fn_regions_tree_revision);
