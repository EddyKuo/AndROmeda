-- Mercenary skill cooldowns kept across a logout (RoServer.Core/Skills/MercenarySkills.cs, written by
-- RoServer.Host/Persistence/CompanionStore.cs). Follows rathena sql-files/main.sql:1076-1085 `skillcooldown_mercenary`
-- (mer_id, skill, tick): tick is the time left in ms when the mercenary was saved (mercenary_save,
-- src/map/mercenary.cpp:234-259); the rows go with the mercenary (mapif_mercenary_delete, src/char/int_mercenary.cpp:185-194).

CREATE TABLE skillcooldown_mercenary (
    mer_id integer  NOT NULL REFERENCES mercenary ON DELETE CASCADE,
    skill  smallint NOT NULL DEFAULT 0,
    tick   bigint   NOT NULL,
    PRIMARY KEY (mer_id, skill)
);
