-- Script variables with rathena's semantics (sql-files/main.sql: char_reg_num/_str, acc_reg_num/_str,
-- global_acc_reg_num/_str, mapreg). 0001 created char_var, account_var and server_var (PRD §4.3 D3);
-- this makes them hold what rathena holds:
--  * index is "int unsigned" in rathena (arrays go up to SCRIPT_MAX_ARRAYSIZE = 2^32 - 2): bigint here.
--  * string values are raw bytes as the script wrote them (Big5, Latin-1..., PRD §5.9), not UTF-8 text:
--    bytea, limited like rathena's varchar(254) (mapreg varchar(255)) in bytes (D6: octet_length).
--  * key is the variable name in lower case (names are case-insensitive, PRD §5.4), up to 32 bytes.

ALTER TABLE char_var
    ALTER COLUMN index TYPE bigint,
    ALTER COLUMN str_value TYPE bytea USING convert_to(str_value, 'UTF8'),
    ADD CONSTRAINT char_var_index_range CHECK (index >= 0 AND index <= 4294967294),
    ADD CONSTRAINT char_var_str_len CHECK (octet_length(str_value) <= 254);

ALTER TABLE account_var
    ALTER COLUMN index TYPE bigint,
    ALTER COLUMN str_value TYPE bytea USING convert_to(str_value, 'UTF8'),
    ADD CONSTRAINT account_var_index_range CHECK (index >= 0 AND index <= 4294967294),
    ADD CONSTRAINT account_var_str_len CHECK (octet_length(str_value) <= 254);

ALTER TABLE server_var
    ALTER COLUMN index TYPE bigint,
    ALTER COLUMN str_value TYPE bytea USING convert_to(str_value, 'UTF8'),
    ADD CONSTRAINT server_var_index_range CHECK (index >= 0 AND index <= 4294967294),
    ADD CONSTRAINT server_var_str_len CHECK (octet_length(str_value) <= 255);
