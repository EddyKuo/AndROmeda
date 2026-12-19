-- Quest log (rathena sql-files/main.sql `quest`: char_id, quest_id, state enum('0','1','2'),
-- time int unsigned, count1..count3). One row per quest the character has taken; the row is gone
-- after erasequest. time is the expiry as unix seconds (0 = no limit), kept as rathena keeps it.
-- Written with the character save (RoServer.Host/Persistence/PlayerStore.cs).

CREATE TABLE quest (
    char_id  integer  NOT NULL REFERENCES "char" ON DELETE CASCADE,
    quest_id integer  NOT NULL,
    state    smallint NOT NULL DEFAULT 0 CHECK (state BETWEEN 0 AND 2), -- e_quest_state: 0 inactive, 1 active, 2 complete
    time     bigint   NOT NULL DEFAULT 0 CHECK (time BETWEEN 0 AND 4294967295),
    count1   integer  NOT NULL DEFAULT 0,
    count2   integer  NOT NULL DEFAULT 0,
    count3   integer  NOT NULL DEFAULT 0,
    PRIMARY KEY (char_id, quest_id)
);
