CREATE TABLE game (
    app_id          INTEGER PRIMARY KEY,
    name            TEXT    NOT NULL,
    library_path    TEXT,
    install_dir     TEXT,
    size_bytes      INTEGER,
    last_updated    TEXT,
    last_seen_at    TEXT    NOT NULL
);
CREATE INDEX idx_game_name ON game(name);
