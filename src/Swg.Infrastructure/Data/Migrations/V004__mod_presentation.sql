-- 模组展示信息：真实名字（来自模组自带元数据）与图标（来自创意工坊内容目录）。
-- 都允许为空：读不到就退回“工坊物品 <id>”和首字母占位，不编造。
ALTER TABLE mod ADD COLUMN display_name TEXT;
ALTER TABLE mod ADD COLUMN icon_path TEXT;
