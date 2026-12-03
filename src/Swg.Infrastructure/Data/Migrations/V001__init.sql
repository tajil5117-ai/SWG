-- V001__init：SWG 首版 Schema
-- 依据《02 技术架构》§6.2（v2 草案）。六维状态各自成列，禁止合并（REQ-01 / UI-04）。
-- 时间统一 UTC ISO-8601 文本；路径统一"相对资料库根 + library_root_id"。

CREATE TABLE IF NOT EXISTS schema_version(version INTEGER PRIMARY KEY, applied_at TEXT NOT NULL);

CREATE TABLE IF NOT EXISTS library_root(id INTEGER PRIMARY KEY, path TEXT NOT NULL UNIQUE, label TEXT,
             kind TEXT NOT NULL,           -- local | network | removable
             online INTEGER NOT NULL DEFAULT 1,
             last_seen_at TEXT NOT NULL);

CREATE TABLE IF NOT EXISTS mod(id INTEGER PRIMARY KEY, workshop_id TEXT, app_id INTEGER, name TEXT, author TEXT,
    source TEXT NOT NULL DEFAULT 'workshop',      -- workshop | external（REQ-08）
    identity_confidence TEXT,                     -- confirmed | provisional
    first_seen_at TEXT NOT NULL,
    user_tag TEXT, user_note TEXT, user_hidden INTEGER DEFAULT 0,
    UNIQUE(app_id, workshop_id));

-- 六维状态：订阅 / 平台 / 文件 / 完整性 / 保护 / 用户管理
CREATE TABLE IF NOT EXISTS mod_state(mod_id INTEGER PRIMARY KEY REFERENCES mod(id) ON DELETE CASCADE,
    subscription TEXT NOT NULL,   -- subscribed | unsubscribed | unknown | not_applicable
    platform     TEXT NOT NULL,   -- available | delisted_suspected | delisted | unknown
    file         TEXT NOT NULL,   -- present | partial | missing | unreadable | unknown
    integrity    TEXT NOT NULL,   -- verified | modified | unverified | unknown
    protection   TEXT NOT NULL,   -- protected_link | backup_only | unprotected | failed | unknown
    user_manage  TEXT NOT NULL,   -- tracked | ignored | archived_by_user
    updated_at TEXT NOT NULL);

CREATE TABLE IF NOT EXISTS mod_copy(id INTEGER PRIMARY KEY, mod_id INTEGER REFERENCES mod(id) ON DELETE CASCADE,
         library_root_id INTEGER REFERENCES library_root(id),
         rel_path TEXT NOT NULL, size_bytes INTEGER NOT NULL,
         is_primary INTEGER NOT NULL DEFAULT 0,
         copy_file_state TEXT, copy_integrity TEXT, copy_protection TEXT,
         content_fingerprint TEXT,
         last_seen_at TEXT,
         UNIQUE(mod_id, library_root_id, rel_path));

CREATE TABLE IF NOT EXISTS file_record(id INTEGER PRIMARY KEY, mod_copy_id INTEGER REFERENCES mod_copy(id) ON DELETE CASCADE,
            rel_path TEXT NOT NULL, size_bytes INTEGER, mtime_utc TEXT,
            sha256 TEXT,                    -- 可空：未校验
            is_hard_link INTEGER DEFAULT 0,
            link_target TEXT,
            UNIQUE(mod_copy_id, rel_path));

CREATE TABLE IF NOT EXISTS baseline(id INTEGER PRIMARY KEY, version TEXT NOT NULL UNIQUE, created_at TEXT NOT NULL,
         note TEXT, mod_count INTEGER NOT NULL);

CREATE TABLE IF NOT EXISTS baseline_file(id INTEGER PRIMARY KEY, baseline_id INTEGER REFERENCES baseline(id) ON DELETE CASCADE,
              mod_id INTEGER NOT NULL, rel_path TEXT NOT NULL,
              sha256 TEXT NOT NULL, size_bytes INTEGER NOT NULL);

-- 基线与保护副本、独立备份是三种东西，禁止互相代称
CREATE TABLE IF NOT EXISTS protection_backup(id INTEGER PRIMARY KEY, mod_id INTEGER REFERENCES mod(id) ON DELETE CASCADE,
    kind TEXT NOT NULL,             -- hard_link | independent
    root TEXT NOT NULL, rel_path TEXT NOT NULL,
    size_bytes INTEGER, file_count INTEGER,
    sha256_manifest TEXT,
    verified_at TEXT,
    -- N-12：校验失败必须能落库，否则 UI 只能显示"未校验"（违反 §12.4 四态）
    verify_state TEXT NOT NULL DEFAULT 'unverified',  -- verified | unverified | failed
    verify_failed_at TEXT,
    verify_reason TEXT,             -- content_mismatch | file_missing | read_error | null
    created_at TEXT NOT NULL);

CREATE TABLE IF NOT EXISTS restore_plan(id INTEGER PRIMARY KEY, created_at TEXT, mode TEXT,   -- dry-run | execute
    total_files INTEGER, total_bytes INTEGER, status TEXT,
    plan_json TEXT NOT NULL);

CREATE TABLE IF NOT EXISTS restore_item(id INTEGER PRIMARY KEY, plan_id INTEGER REFERENCES restore_plan(id) ON DELETE CASCADE,
    mod_id INTEGER, source_kind TEXT,     -- independent_backup | hard_link | other_backup | steam_redownload
    source_path TEXT, target_path TEXT, priority INTEGER, status TEXT, error TEXT);

CREATE TABLE IF NOT EXISTS workshop_probe(id INTEGER PRIMARY KEY, app_id INTEGER, workshop_id INTEGER,
    checked_at TEXT NOT NULL, outcome TEXT NOT NULL,
    http_status INTEGER, is_valid_evidence INTEGER NOT NULL DEFAULT 0,
    note TEXT);

CREATE TABLE IF NOT EXISTS scan_session(id INTEGER PRIMARY KEY, started_at TEXT, finished_at TEXT,
             kind TEXT,                -- quick | full
             status TEXT, files_scanned INTEGER,
             issues_found INTEGER, error TEXT);

CREATE TABLE IF NOT EXISTS scan_issue(id INTEGER PRIMARY KEY, session_id INTEGER REFERENCES scan_session(id) ON DELETE CASCADE,
           severity TEXT, code TEXT, title TEXT, detail TEXT,
           dimension TEXT,             -- subscription|platform|file|integrity|protection|user
           target TEXT, created_at TEXT);

CREATE TABLE IF NOT EXISTS operation_log(id INTEGER PRIMARY KEY, at TEXT NOT NULL, category TEXT NOT NULL,
              action TEXT NOT NULL, target TEXT, result TEXT,
              risk_level TEXT,                  -- L0 | L1 | L2
              detail_json TEXT, duration_ms INTEGER);

CREATE TABLE IF NOT EXISTS db_backup(id INTEGER PRIMARY KEY, created_at TEXT NOT NULL, path TEXT NOT NULL,
    reason TEXT NOT NULL,        -- pre_migration | user_initiated | pre_restore
    size_bytes INTEGER, schema_version TEXT, verify_result TEXT, note TEXT);

CREATE TABLE IF NOT EXISTS setting(key TEXT PRIMARY KEY, value TEXT NOT NULL, updated_at TEXT NOT NULL);

CREATE INDEX ix_mod_state_platform ON mod_state(platform);
CREATE INDEX ix_mod_copy_mod ON mod_copy(mod_id);
CREATE INDEX ix_file_record_copy ON file_record(mod_copy_id);
CREATE INDEX ix_protection_backup_mod ON protection_backup(mod_id, kind);
CREATE INDEX ix_workshop_probe_target ON workshop_probe(app_id, workshop_id, checked_at);
CREATE INDEX ix_scan_issue_session ON scan_issue(session_id, severity);
CREATE INDEX ix_operation_log_at ON operation_log(at);
CREATE INDEX ix_restore_item_plan ON restore_item(plan_id);
