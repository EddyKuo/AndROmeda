-- Marketshop stock (NPCTYPE_MARKETSHOP; RoServer.Core/Economy/NpcMarket.cs, written by
-- RoServer.Host/Persistence/NpcMarketStore.cs). Follows rathena sql-files/main.sql:876-883 `market`
-- (name, nameid, price, amount, flag; key name + nameid): name is the NPC's unique name, amount the stock
-- (-1 unlimited), flag 1 an item added by npcshopitem / npcshopadditem.

CREATE TABLE market (
    name   varchar(50) NOT NULL,
    nameid integer     NOT NULL,
    price  integer     NOT NULL,
    amount integer     NOT NULL,
    flag   smallint    NOT NULL DEFAULT 0,
    PRIMARY KEY (name, nameid)
);
