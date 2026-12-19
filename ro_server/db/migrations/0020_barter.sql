-- Barter shop stock (NPCTYPE_BARTER; RoServer.Core/Economy/NpcBarter.cs, written by
-- RoServer.Host/Persistence/NpcBarterStore.cs). Follows rathena sql-files/main.sql:97-102 `barter`
-- (name, index, amount; key name + index): name is the barter's name in npc/barters.yml, index the item's Index
-- there, amount the stock left. Only items with a limited stock have a row. rathena's amount is
-- SMALLINT UNSIGNED; an integer here keeps a stock above 65535 whole.

CREATE TABLE barter (
    name   varchar(50) NOT NULL,
    "index" integer    NOT NULL,
    amount integer     NOT NULL,
    PRIMARY KEY (name, "index")
);
