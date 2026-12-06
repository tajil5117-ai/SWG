-- 模组停用 / 删除记录。
-- 停用只是把工坊目录整目录移到隔离区，state='isolated'，之后可以原路移回（state='resumed'）。
-- 删除不动保护副本，也不碰 Steam 订阅状态，只记录"这个目录被删了"，state='deleted'。
CREATE TABLE IF NOT EXISTS mod_cleanup (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    mod_id INTEGER NOT NULL,
    app_id INTEGER NOT NULL,
    workshop_id TEXT NOT NULL,
    original_path TEXT NOT NULL,
    isolated_path TEXT NOT NULL,
    state TEXT NOT NULL,
    created_at TEXT NOT NULL,
    updated_at TEXT
);

CREATE INDEX IF NOT EXISTS ix_mod_cleanup_mod ON mod_cleanup(mod_id);
