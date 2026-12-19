-- Warp Portal memo points and skill cooldowns (RoServer.Core/Skills/WarpMenu.cs, UnitSkill.cs; written by
-- RoServer.Host/Persistence/SkillStore.cs).
--
-- memo follows rathena sql-files/main.sql `memo` (memo_id, char_id, map, x, y); the slot order is kept in
-- memo_id order as rathena's char server reads it (ORDER BY memo_id, MAX_MEMOPOINTS rows).
-- skillcooldown follows `skillcooldown` (account_id, char_id, skill, tick): tick is the time left in ms.
-- rathena writes the rows when the player leaves and deletes them once read back; here every save writes the
-- cooldowns still running and loading reads them (the rows are rewritten by the next save).

CREATE TABLE memo (
    memo_id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    char_id integer     NOT NULL REFERENCES "char" ON DELETE CASCADE,
    map     varchar(11) NOT NULL DEFAULT '',
    x       smallint    NOT NULL DEFAULT 0,
    y       smallint    NOT NULL DEFAULT 0
);
CREATE INDEX memo_char_id ON memo (char_id);

CREATE TABLE skillcooldown (
    account_id integer  NOT NULL,
    char_id    integer  NOT NULL REFERENCES "char" ON DELETE CASCADE,
    skill      smallint NOT NULL DEFAULT 0,
    tick       bigint   NOT NULL,
    PRIMARY KEY (char_id, skill)
);
