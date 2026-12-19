-- bonus_script entries kept over logout (RoServer.Core/Status/BonusScripts.cs; written by
-- RoServer.Host/Persistence/BonusScriptStore.cs). Follows rathena sql-files/main.sql:118-129 `bonus_script`
-- (char_id, script, tick, flag, type, icon): tick is the time left in ms. Like rathena's char server
-- (char_mapif.cpp:1280-1380) every save deletes the character's rows and writes the entries it was sent.

CREATE TABLE bonus_script (
    char_id integer  NOT NULL REFERENCES "char" ON DELETE CASCADE,
    script  text     NOT NULL,
    tick    bigint   NOT NULL DEFAULT 0,
    flag    integer  NOT NULL DEFAULT 0,
    type    smallint NOT NULL DEFAULT 0,
    icon    smallint NOT NULL DEFAULT -1
);
CREATE INDEX bonus_script_char_id ON bonus_script (char_id);
