-- 保护策略：按游戏 / 按模组决定"要不要自动建硬链接"。
-- 语义：模组级 > 游戏级 > 全局默认（默认 = 自动）。
CREATE TABLE IF NOT EXISTS protection_policy(
    scope TEXT NOT NULL,               -- game | mod
    target_key TEXT NOT NULL,          -- game: appId；mod: workshopId
    enabled INTEGER NOT NULL,          -- 1 允许自动保护 / 0 不自动
    updated_at TEXT NOT NULL,
    PRIMARY KEY(scope, target_key)
);
