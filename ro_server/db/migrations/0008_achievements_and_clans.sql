-- Achievements and clans (M5). Ported from rathena sql-files/main.sql (commit 1c33058), GPL-3.0:
-- `achievement` (lines 31-48), `clan` with its rows (351-371) and `clan_alliance` with its rows (373-395).
--  * achievement: one row per achievement a character has; count1..count10 are the objective counters,
--    completed / rewarded the times it was completed and its reward claimed (NULL = not yet).
--    Written with the character save (RoServer.Host/Persistence/M5Persistence.cs).
--  * clan / clan_alliance: the four clans of rathena and who they are allied with (opposition 0) or
--    against (opposition 1). Read once at start; char.clan_id (0001) holds a character's clan.
-- Cash and Kafra points and the bank vault are account variables (#CASHPOINTS, #KAFRAPOINTS, #BANKVAULT)
-- in account_var, as in rathena; they need no table of their own.

CREATE TABLE achievement (
    char_id   integer NOT NULL REFERENCES "char" ON DELETE CASCADE,
    id        bigint  NOT NULL CHECK (id >= 0),
    count1    integer NOT NULL DEFAULT 0 CHECK (count1 >= 0),
    count2    integer NOT NULL DEFAULT 0 CHECK (count2 >= 0),
    count3    integer NOT NULL DEFAULT 0 CHECK (count3 >= 0),
    count4    integer NOT NULL DEFAULT 0 CHECK (count4 >= 0),
    count5    integer NOT NULL DEFAULT 0 CHECK (count5 >= 0),
    count6    integer NOT NULL DEFAULT 0 CHECK (count6 >= 0),
    count7    integer NOT NULL DEFAULT 0 CHECK (count7 >= 0),
    count8    integer NOT NULL DEFAULT 0 CHECK (count8 >= 0),
    count9    integer NOT NULL DEFAULT 0 CHECK (count9 >= 0),
    count10   integer NOT NULL DEFAULT 0 CHECK (count10 >= 0),
    completed timestamptz,
    rewarded  timestamptz,
    PRIMARY KEY (char_id, id)
);

CREATE TABLE clan (
    clan_id    integer PRIMARY KEY,
    name       varchar(24) NOT NULL DEFAULT '',
    master     varchar(24) NOT NULL DEFAULT '',
    mapname    varchar(24) NOT NULL DEFAULT '',
    max_member smallint    NOT NULL DEFAULT 0 CHECK (max_member >= 0)
);

INSERT INTO clan (clan_id, name, master, mapname, max_member) VALUES
    (1, 'Swordman Clan', 'Raffam Oranpere', 'prontera', 500),
    (2, 'Arcwand Clan', 'Devon Aire', 'geffen', 500),
    (3, 'Golden Mace Clan', 'Berman Aire', 'prontera', 500),
    (4, 'Crossbow Clan', 'Shaam Rumi', 'payon', 500);

CREATE TABLE clan_alliance (
    clan_id     integer NOT NULL REFERENCES clan ON DELETE CASCADE,
    opposition  smallint NOT NULL DEFAULT 0 CHECK (opposition IN (0, 1)), -- 0 ally, 1 antagonist
    alliance_id integer NOT NULL REFERENCES clan ON DELETE CASCADE,
    name        varchar(24) NOT NULL DEFAULT '',
    PRIMARY KEY (clan_id, alliance_id)
);

CREATE INDEX clan_alliance_alliance_id ON clan_alliance (alliance_id); -- rathena KEY alliance_id

INSERT INTO clan_alliance (clan_id, opposition, alliance_id, name) VALUES
    (1, 0, 3, 'Golden Mace Clan'),
    (2, 0, 3, 'Golden Mace Clan'),
    (2, 1, 4, 'Crossbow Clan'),
    (3, 0, 1, 'Swordman Clan'),
    (3, 0, 2, 'Arcwand Clan'),
    (3, 0, 4, 'Crossbow Clan'),
    (4, 0, 3, 'Golden Mace Clan'),
    (4, 1, 2, 'Arcwand Clan');
