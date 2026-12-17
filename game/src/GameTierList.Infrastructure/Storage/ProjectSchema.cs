namespace GameTierList.Infrastructure.Storage;

internal static class ProjectSchema
{
    public const int Version = 4;
    public const string ApplicationId = "GameTierList.ReplayProject";

    public const string Create = """
        CREATE TABLE project_meta (
            key   TEXT PRIMARY KEY,
            value TEXT NOT NULL
        ) STRICT;

        CREATE TABLE items (
            game_id TEXT PRIMARY KEY CHECK (length(game_id)=36),
            app_id INTEGER UNIQUE CHECK (app_id BETWEEN 1 AND 4294967295)
        ) STRICT;

        CREATE TABLE snapshots (
            id       TEXT PRIMARY KEY CHECK (length(id) = 36),
            year INTEGER CHECK(year BETWEEN 1900 AND 2200),
            played INTEGER, manual INTEGER NOT NULL, reviewed INTEGER NOT NULL,
            combined INTEGER NOT NULL CHECK(combined IN (0,1)),
            library INTEGER NOT NULL CHECK(library BETWEEN 0 AND 3)
        ) STRICT;

        CREATE TABLE occurrences (
            snapshot_id TEXT NOT NULL REFERENCES snapshots(id),
            ordinal INTEGER NOT NULL CHECK(ordinal >= 0),
            game_id TEXT NOT NULL REFERENCES items(game_id),
            facts BLOB,
            title TEXT,
            included INTEGER NOT NULL CHECK(included IN (0,1)),
            annual_records BLOB, product TEXT,
            PRIMARY KEY(snapshot_id,ordinal), UNIQUE(snapshot_id,game_id)
        ) STRICT;

        CREATE TABLE assets (
            hash          TEXT PRIMARY KEY CHECK (length(hash) = 64 AND hash NOT GLOB '*[^0-9a-f]*'),
            format        TEXT NOT NULL CHECK (format IN ('jpg', 'png', 'webp')),
            width         INTEGER NOT NULL CHECK (width > 0),
            height        INTEGER NOT NULL CHECK (height > 0),
            byte_length   INTEGER NOT NULL CHECK (byte_length > 0),
            relative_path TEXT NOT NULL UNIQUE CHECK (relative_path = 'assets/' || hash || '.' || format)
        ) STRICT;

        CREATE TABLE collections (
            id                  TEXT PRIMARY KEY CHECK (length(id) = 36),
            name                TEXT NOT NULL CHECK (length(trim(name)) > 0),
            year INTEGER CHECK (year BETWEEN 1900 AND 2200),
            applied_snapshot_id TEXT NOT NULL REFERENCES snapshots (id),
            ordinal             INTEGER NOT NULL UNIQUE CHECK (ordinal >= 0)
        ) STRICT;

        CREATE TABLE collection_entries (
            collection_id         TEXT NOT NULL REFERENCES collections (id) ON DELETE CASCADE,
            game_id TEXT NOT NULL REFERENCES items (game_id),
            ordinal               INTEGER NOT NULL CHECK (ordinal >= 0),
            included              INTEGER NOT NULL CHECK (included IN (0, 1)),
            source_missing        INTEGER NOT NULL CHECK (source_missing IN (0, 1)),
            title_override        TEXT CHECK (title_override IS NULL OR length(trim(title_override)) > 0),
            accepted_snapshot_id  TEXT NOT NULL,
            accepted_ordinal      INTEGER NOT NULL,
            cover_asset_hash      TEXT REFERENCES assets (hash),
            cover_snapshot_id     TEXT,
            cover_ordinal         INTEGER,
            grid_id INTEGER, lookup_title TEXT,
            status INTEGER NOT NULL CHECK(status BETWEEN 0 AND 4),
            replaying INTEGER NOT NULL CHECK(replaying IN (0,1)),
            perfect INTEGER NOT NULL CHECK(perfect IN (0,1)),
            steam_cover INTEGER NOT NULL CHECK(steam_cover IN (0,1)),
            original_hash TEXT REFERENCES assets(hash),
            original_snapshot TEXT, original_ordinal INTEGER, original_grid INTEGER,
            original_steam INTEGER NOT NULL CHECK(original_steam IN (0,1)),
            info BLOB,
            FOREIGN KEY(original_snapshot,original_ordinal) REFERENCES occurrences(snapshot_id,ordinal),
            CHECK ((original_hash IS NULL) = (original_snapshot IS NULL) AND (original_hash IS NULL) = (original_ordinal IS NULL)),
            PRIMARY KEY(collection_id,game_id),
            UNIQUE(collection_id,ordinal),
            FOREIGN KEY(accepted_snapshot_id,accepted_ordinal) REFERENCES occurrences(snapshot_id,ordinal),
            FOREIGN KEY(cover_snapshot_id,cover_ordinal) REFERENCES occurrences(snapshot_id,ordinal),
            CHECK ((cover_asset_hash IS NULL) = (cover_snapshot_id IS NULL)
                 AND (cover_asset_hash IS NULL) = (cover_ordinal IS NULL))
        ) STRICT;

        CREATE TABLE boards (
            id            TEXT PRIMARY KEY CHECK (length(id) = 36),
            collection_id TEXT NOT NULL REFERENCES collections (id),
            name          TEXT NOT NULL CHECK (length(trim(name)) > 0),
            ordinal       INTEGER NOT NULL UNIQUE CHECK (ordinal >= 0)
        ) STRICT;

        CREATE TABLE tiers (
            board_id TEXT NOT NULL REFERENCES boards (id) ON DELETE CASCADE,
            id       TEXT NOT NULL CHECK (length(id) = 36),
            ordinal  INTEGER NOT NULL CHECK (ordinal >= 0),
            name     TEXT NOT NULL CHECK (length(trim(name)) > 0),
            color    TEXT NOT NULL CHECK (length(color) = 7 AND color GLOB '#[0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]'),
            PRIMARY KEY (board_id, id),
            UNIQUE (board_id, ordinal)
        ) STRICT;

        CREATE TABLE board_entries (
            board_id          TEXT NOT NULL REFERENCES boards (id) ON DELETE CASCADE,
            game_id TEXT NOT NULL REFERENCES items (game_id),
            copy_number       INTEGER NOT NULL CHECK (copy_number >= 1),
            seed              INTEGER NOT NULL CHECK (seed >= 0),
            pinned_title      TEXT NOT NULL CHECK (length(trim(pinned_title)) > 0),
            pinned_asset_hash TEXT REFERENCES assets (hash),
            tier_id           TEXT,
            tier_position     INTEGER CHECK (tier_position IS NULL OR tier_position >= 0),
            PRIMARY KEY (board_id, game_id, copy_number),
            UNIQUE (board_id, seed),
            UNIQUE (board_id, tier_id, tier_position),
            FOREIGN KEY (board_id, tier_id) REFERENCES tiers (board_id, id),
            CHECK ((tier_id IS NULL) = (tier_position IS NULL))
        ) STRICT;

        """;
}
