-- Status changes kept over logout (RoServer.Core/Status/ScData.cs; written by RoServer.Host/Persistence/ScDataStore.cs).
-- Follows rathena sql-files/main.sql:946-956 `sc_data` (account_id, char_id, type, tick, val1..val4) with the same
-- primary key (char_id, type): tick is the time left in ms, -1 for INFINITE_TICK (a status without a timer, such as
-- SC_PUSH_CART or SC_DAILYSENDMAILCNT). Like rathena's char server every save deletes the character's rows and
-- writes the statuses it was sent (char_mapif.cpp:946-985).

CREATE TABLE sc_data (
    account_id integer  NOT NULL,
    char_id    integer  NOT NULL REFERENCES "char" ON DELETE CASCADE,
    type       smallint NOT NULL,
    tick       bigint   NOT NULL,
    val1       integer  NOT NULL DEFAULT 0,
    val2       integer  NOT NULL DEFAULT 0,
    val3       integer  NOT NULL DEFAULT 0,
    val4       integer  NOT NULL DEFAULT 0,
    PRIMARY KEY (char_id, type)
);
