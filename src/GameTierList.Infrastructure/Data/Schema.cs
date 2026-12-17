namespace GameTierList.Infrastructure.Data;

internal static class Schema
{
    internal const int ApplicationId = 0x47544C31; // GTL1
    internal const int Version = 1;

    internal const int DetailsVersion = 2;
    internal const int CreditVersion = 3;

    // Keep v2 unchanged for files without provider artwork. Older readers must
    // decline a credited collection rather than drop its provenance on copy.
    internal static readonly string AddCredits = FormattableString.Invariant($"""
        PRAGMA user_version = {CreditVersion};
        ALTER TABLE details ADD COLUMN steam_grid_id INTEGER
            CHECK (steam_grid_id IS NULL OR (steam_grid_id > 0 AND rgb IS NOT NULL AND checksum IS NOT NULL));
        """);

    internal static readonly string AddDetails = FormattableString.Invariant($"""
        PRAGMA user_version = {DetailsVersion};
        CREATE TABLE details (
            game_id TEXT PRIMARY KEY REFERENCES games,
            source_title TEXT,
            rgb BLOB,
            checksum BLOB,
            CHECK ((rgb IS NULL AND checksum IS NULL) OR
                (length(rgb)={GameTierList.Core.Cover.ByteCount} AND length(checksum)=32))
        ) STRICT;
        """);

    internal static readonly string Create = FormattableString.Invariant($"""
        PRAGMA application_id = {ApplicationId};
        PRAGMA user_version = {Version};
        CREATE TABLE annual (
            year INTEGER PRIMARY KEY CHECK(year BETWEEN 1 AND 9999),
            games_played INTEGER CHECK(games_played BETWEEN 0 AND 2147483647),
            manual_only INTEGER NOT NULL CHECK(manual_only IN (0,1)),
            row_count INTEGER NOT NULL CHECK(row_count > 0)
        ) STRICT;
        CREATE TABLE games (
            game_id TEXT PRIMARY KEY,
            app_id INTEGER NOT NULL UNIQUE CHECK(app_id BETWEEN 1 AND 4294967295)
        ) STRICT;
        CREATE TABLE observations (
            year INTEGER NOT NULL REFERENCES annual,
            game_id TEXT NOT NULL REFERENCES games,
            ordinal INTEGER NOT NULL CHECK(ordinal >= 0),
            demo INTEGER CHECK(demo IN (0,1)),
            playtest INTEGER CHECK(playtest IN (0,1)),
            sessions INTEGER CHECK(sessions BETWEEN 0 AND 2147483647),
            share_x100 INTEGER CHECK(share_x100 BETWEEN 0 AND 10000),
            played_controller INTEGER CHECK(played_controller IN (0,1)),
            played_vr INTEGER CHECK(played_vr IN (0,1)),
            played_deck INTEGER CHECK(played_deck IN (0,1)),
            PRIMARY KEY(year, game_id),
            UNIQUE(year, ordinal)
        ) STRICT;
        CREATE TABLE reviews (
            year INTEGER PRIMARY KEY REFERENCES annual,
            count_reviewed INTEGER NOT NULL CHECK(count_reviewed IN (0,1))
        ) STRICT;
        CREATE TABLE choices (
            game_id TEXT PRIMARY KEY REFERENCES games,
            position INTEGER NOT NULL UNIQUE CHECK(position >= 0),
            included INTEGER NOT NULL CHECK(included IN (0,1)),
            title_override TEXT
        ) STRICT;
        """);
}
