-- 行政区域树写入版本，固定技术行与应用约定一致。
CREATE TABLE `fn_regions_tree_revision` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `Revision` bigint NOT NULL COMMENT '已提交的区域树版本',
  PRIMARY KEY (`Id`),
  CONSTRAINT `CK_fn_regions_tree_revision_Singleton` CHECK (((`Id` = 0x01a26c60cd3b7ea6bd21e6d0253122b3) and (`Revision` > 0)))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='行政区域树写入版本';
INSERT INTO fn_regions_tree_revision (Id, Revision) VALUES (UNHEX('01A26C60CD3B7EA6BD21E6D0253122B3'),1);
