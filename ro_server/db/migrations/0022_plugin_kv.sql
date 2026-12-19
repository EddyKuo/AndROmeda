-- The key / value store of the L2 plugins (IPluginContext.Store, Game API 0.55; written by
-- RoServer.Modules.Persistence/PluginKvStore.cs). Not in rathena: ro_server's plugins only
-- (docs/9-archive/91-plans/917-plugin-platform-architecture.md §9 item 4, §11). scope: 0 server (owner_id 0),
-- 1 account (owner_id = account_id), 2 character (owner_id = char_id). The value is json, not jsonb, so a plugin
-- gets back the text it stored (the in-memory store in tests does the same). A character's rows go when the
-- character is deleted (CharStore.DeleteAsync); nothing else removes rows, not even unloading the plugin.

CREATE TABLE plugin_kv (
    plugin_id  varchar(64) NOT NULL,
    scope      smallint    NOT NULL CHECK (scope BETWEEN 0 AND 2),
    owner_id   integer     NOT NULL,
    key        varchar(64) NOT NULL,
    value      json        NOT NULL,
    updated_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (plugin_id, scope, owner_id, key),
    CHECK ((scope = 0) = (owner_id = 0))
);
CREATE INDEX plugin_kv_owner ON plugin_kv (scope, owner_id);
