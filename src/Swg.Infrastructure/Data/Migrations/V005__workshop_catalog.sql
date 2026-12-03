-- 创意工坊公开信息缓存（标题/封面/可见性/封禁）。只做展示与线索，不参与“下架”判定：
-- 下架仍由《03》双重证据 + 6 小时间隔决定，这里的 banned/not_found 只是一条证据。
CREATE TABLE workshop_catalog (
    workshop_id  INTEGER PRIMARY KEY,
    app_id       INTEGER,
    outcome      TEXT NOT NULL,              -- found / not_found / rate_limited / network_error / parse_error
    title        TEXT,
    preview_url  TEXT,
    banned       INTEGER,
    visibility   INTEGER,
    subscriptions INTEGER,
    checked_at   TEXT NOT NULL,
    detail       TEXT
);
CREATE INDEX idx_workshop_catalog_checked ON workshop_catalog(checked_at);
