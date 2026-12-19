-- RODEX mail and the cart type (RoServer.Core/Items/Mail.cs, Cart.cs; written by
-- RoServer.Host/Persistence/MarketStore.cs).
--
-- mail follows rathena sql-files/main.sql `mail` (id, send_name, send_id, dest_name,
-- dest_id, title, message, time, status, zeny, type). Attachments are item rows with
-- container 4 and mail_id set (D1; rathena keeps them in `mail_attachments`); they have
-- no char_id, so deleting the sender keeps the mail. The receiver's mails go with the
-- receiver. Mail expiry (mail_return_days, scheduled deletion) is not ported.

CREATE TABLE mail (
    id        bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    send_name varchar(23) NOT NULL DEFAULT '',
    send_id   integer     NOT NULL DEFAULT 0,                   -- 0: sent by an NPC or the server (MAIL_TYPE_NPC)
    dest_name varchar(23) NOT NULL DEFAULT '',
    dest_id   integer     NOT NULL REFERENCES "char" ON DELETE CASCADE,
    title     varchar(39) NOT NULL DEFAULT '',                  -- MAIL_TITLE_LENGTH 40 with its NUL
    message   varchar(499) NOT NULL DEFAULT '',                 -- MAIL_BODY_LENGTH 500 with its NUL
    time      bigint      NOT NULL DEFAULT 0,                   -- unix seconds
    status    smallint    NOT NULL DEFAULT 0 CHECK (status BETWEEN 0 AND 4), -- mail_status: 0 new, 1 unread, 2 read, 3 deleted, 4 returned
    zeny      integer     NOT NULL DEFAULT 0 CHECK (zeny >= 0),
    type      smallint    NOT NULL DEFAULT 0                    -- mail_inbox_type: 0 normal, 1 account, 2 returned
);
CREATE INDEX mail_dest ON mail (dest_id, status);

ALTER TABLE item ADD CONSTRAINT item_mail_fk FOREIGN KEY (mail_id) REFERENCES mail (id) ON DELETE CASCADE;
CREATE INDEX item_mail ON item (mail_id) WHERE mail_id IS NOT NULL;

-- NEW_CARTS keeps the cart as status SC_PUSH_CART (val1 = cart type) saved with the other
-- statuses (rathena sc_data). Until status changes are saved, the type lives here.
CREATE TABLE char_cart (
    char_id   integer  PRIMARY KEY REFERENCES "char" ON DELETE CASCADE,
    cart_type smallint NOT NULL CHECK (cart_type BETWEEN 1 AND 13)  -- MAX_CARTS 13
);
