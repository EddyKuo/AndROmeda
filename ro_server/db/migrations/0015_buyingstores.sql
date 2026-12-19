-- Buying stores kept for @autotrade (RoServer.Core/Items/Autotrade.cs; written by RoServer.Host/Persistence/AutotradeStore.cs).
-- Follows rathena sql-files/main.sql:131-162 `buyingstore_items` and `buyingstores`. id is the store's buyer id; the
-- directions and sit are numbers here (CHAR(1) there). Every save of a character deletes its store and writes it again
-- when one is open; at server start the autotrade = 1 stores with a limit and items are read and both tables emptied
-- (do_init_buyingstore_autotrade).

CREATE TABLE buyingstores (
    id             integer     NOT NULL PRIMARY KEY,
    account_id     integer     NOT NULL,
    char_id        integer     NOT NULL REFERENCES "char" ON DELETE CASCADE,
    sex            char(1)     NOT NULL DEFAULT 'M',
    map            varchar(20) NOT NULL,
    x              smallint    NOT NULL,
    y              smallint    NOT NULL,
    title          varchar(80) NOT NULL,
    "limit"        integer     NOT NULL,
    body_direction smallint    NOT NULL DEFAULT 4,
    head_direction smallint    NOT NULL DEFAULT 0,
    sit            smallint    NOT NULL DEFAULT 1,
    autotrade      smallint    NOT NULL
);
CREATE INDEX buyingstores_char_id ON buyingstores (char_id);

CREATE TABLE buyingstore_items (
    buyingstore_id integer  NOT NULL REFERENCES buyingstores ON DELETE CASCADE,
    "index"        smallint NOT NULL,
    item_id        integer  NOT NULL,
    amount         smallint NOT NULL,
    price          integer  NOT NULL,
    PRIMARY KEY (buyingstore_id, "index")
);
