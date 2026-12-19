-- Guild storage log and guild castles (M4). What rathena keeps in guild_storage_log and
-- guild_castle (upstream/rathena/sql-files/main.sql:500-521, 617-653). The guild storage itself is
-- item container 3 with guild_id (0001); deleting a guild deletes it (GuildStore.DeleteAsync).
-- Times are timestamptz (D6); cards and random options are arrays instead of rathena's card0..card3
-- and option_id0..option_parm4 columns.

CREATE TABLE guild_storage_log (
    id           bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    guild_id     integer     NOT NULL REFERENCES guild ON DELETE CASCADE,
    time         timestamptz NOT NULL DEFAULT now(),
    char_id      integer     NOT NULL,
    name         varchar(23) NOT NULL,
    nameid       integer     NOT NULL,
    amount       integer     NOT NULL,     -- positive: put in, negative: taken out
    identify     boolean     NOT NULL DEFAULT true,
    refine       smallint    NOT NULL DEFAULT 0,
    attribute    smallint    NOT NULL DEFAULT 0,
    cards        integer[]   NOT NULL DEFAULT '{0,0,0,0}',
    option_id    smallint[]  NOT NULL DEFAULT '{}',
    option_val   smallint[]  NOT NULL DEFAULT '{}',
    option_parm  smallint[]  NOT NULL DEFAULT '{}',
    expire_time  timestamptz,
    unique_id    bigint      NOT NULL DEFAULT 0,
    bound        smallint    NOT NULL DEFAULT 0,
    enchantgrade smallint    NOT NULL DEFAULT 0
);
CREATE INDEX guild_storage_log_guild ON guild_storage_log (guild_id, time DESC);
CREATE INDEX item_guild ON item (guild_id, container) WHERE guild_id IS NOT NULL;

-- One row per castle that was ever written (inter_guildcastle_tosql uses REPLACE INTO).
-- guild_id is NULL for a castle nobody holds (rathena 0); breaking the guild deletes the row
-- like mapif_parse_BreakGuild (upstream/rathena/src/char/int_guild.cpp:1436).
CREATE TABLE guild_castle (
    castle_id   integer  PRIMARY KEY,
    guild_id    integer  REFERENCES guild ON DELETE CASCADE,
    economy     integer  NOT NULL DEFAULT 0,
    defense     integer  NOT NULL DEFAULT 0,
    trigger_e   integer  NOT NULL DEFAULT 0,
    trigger_d   integer  NOT NULL DEFAULT 0,
    next_time   integer  NOT NULL DEFAULT 0,
    pay_time    integer  NOT NULL DEFAULT 0,
    create_time integer  NOT NULL DEFAULT 0,
    visible_c   integer  NOT NULL DEFAULT 0,
    visible_g   integer[] NOT NULL DEFAULT '{0,0,0,0,0,0,0,0}'   -- visibleG0..visibleG7 (MAX_GUARDIANS 8)
);
CREATE INDEX guild_castle_guild ON guild_castle (guild_id);
