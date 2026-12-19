-- Player shops kept for @autotrade (RoServer.Core/Items/Autotrade.cs; written by RoServer.Host/Persistence/AutotradeStore.cs).
-- Follows rathena sql-files/main.sql:1130-1157 `vending_items` and `vendings`. id is the shop's vender id; the
-- directions and sit are numbers here (CHAR(1) there). cartinventory_id is the row id of the cart item in `item`
-- (container 1), not a cart_inventory id. Every save of a character deletes its shop and writes it again when one is
-- open; at server start the autotrade = 1 shops are read and both tables emptied (do_init_vending_autotrade).

CREATE TABLE vendings (
    id             integer     NOT NULL PRIMARY KEY,
    account_id     integer     NOT NULL,
    char_id        integer     NOT NULL REFERENCES "char" ON DELETE CASCADE,
    sex            char(1)     NOT NULL DEFAULT 'M',
    map            varchar(20) NOT NULL,
    x              smallint    NOT NULL,
    y              smallint    NOT NULL,
    title          varchar(80) NOT NULL,
    body_direction smallint    NOT NULL DEFAULT 4,
    head_direction smallint    NOT NULL DEFAULT 0,
    sit            smallint    NOT NULL DEFAULT 1,
    autotrade      smallint    NOT NULL
);
CREATE INDEX vendings_char_id ON vendings (char_id);

CREATE TABLE vending_items (
    vending_id       integer  NOT NULL REFERENCES vendings ON DELETE CASCADE,
    "index"          smallint NOT NULL,
    cartinventory_id bigint   NOT NULL,
    amount           smallint NOT NULL,
    price            integer  NOT NULL,
    PRIMARY KEY (vending_id, "index")
);
