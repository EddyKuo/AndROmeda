-- Test account tester / tester with one novice in Prontera.
-- Plain-text password: login_athena.conf use_MD5_passwords defaults to no.
INSERT INTO `login` (`account_id`, `userid`, `user_pass`, `sex`, `email`, `group_id`)
VALUES (2000000, 'tester', 'tester', 'M', 'tester@localhost', 0);
INSERT INTO `char` (`char_id`, `account_id`, `char_num`, `name`, `class`, `str`, `agi`, `vit`, `int`, `dex`, `luk`,
                    `max_hp`, `hp`, `max_sp`, `sp`, `hair`, `hair_color`, `last_map`, `last_x`, `last_y`,
                    `save_map`, `save_x`, `save_y`, `sex`)
VALUES (150000, 2000000, 0, 'Tester', 0, 5, 5, 5, 5, 5, 5, 40, 40, 11, 11, 1, 0, 'prontera', 156, 191,
        'prontera', 156, 191, 'M');

-- Second test account tester2 / tester (character Tester2) for features that
-- need two players: party invitations, trading.
INSERT INTO `login` (`account_id`, `userid`, `user_pass`, `sex`, `email`, `group_id`)
VALUES (2000001, 'tester2', 'tester', 'F', 'tester2@localhost', 0);
INSERT INTO `char` (`char_id`, `account_id`, `char_num`, `name`, `class`, `str`, `agi`, `vit`, `int`, `dex`, `luk`,
                    `max_hp`, `hp`, `max_sp`, `sp`, `hair`, `hair_color`, `last_map`, `last_x`, `last_y`,
                    `save_map`, `save_x`, `save_y`, `sex`)
VALUES (150001, 2000001, 0, 'Tester2', 0, 5, 5, 5, 5, 5, 5, 40, 40, 11, 11, 2, 1, 'prontera', 158, 191,
        'prontera', 158, 191, 'F');

-- Third test account tester3 / tester: Merchant (class 5) with Basic Skill 9,
-- Vending 1 (MC_VENDING, skill 41), Pushcart 10 (MC_PUSHCART, skill 39) and a cart, plus a few items to move
-- into the cart. With NEW_CARTS (on in rathena's default build) the cart is
-- the status change SC_PUSH_CART (518) with val1 = cart type, saved in
-- sc_data, not the option bit 0x8 (src/map/pc.cpp pc_setcart).
INSERT INTO `login` (`account_id`, `userid`, `user_pass`, `sex`, `email`, `group_id`)
VALUES (2000002, 'tester3', 'tester', 'M', 'tester3@localhost', 0);
INSERT INTO `char` (`char_id`, `account_id`, `char_num`, `name`, `class`, `base_level`, `job_level`, `str`, `agi`,
                    `vit`, `int`, `dex`, `luk`, `max_hp`, `hp`, `max_sp`, `sp`, `option`, `hair`, `hair_color`,
                    `last_map`, `last_x`, `last_y`, `save_map`, `save_x`, `save_y`, `sex`)
VALUES (150002, 2000002, 0, 'Tester3', 5, 10, 10, 20, 5, 10, 1, 10, 5, 150, 150, 40, 40, 0, 3, 2,
        'prontera', 154, 191, 'prontera', 154, 191, 'M');
-- The skill tree needs Enlarge Weight Limit 5 (MC_INCCARRY, 36) before
-- Pushcart, and Pushcart 3 before Vending (rathena db/re/skill_tree.yml);
-- without it the server drops 39 and 41 at login and saves that. Vending
-- costs 30 SP; the server works max SP out as 40 for this character.
INSERT INTO `skill` (`char_id`, `id`, `lv`, `flag`)
VALUES (150002, 1, 9, 0), (150002, 36, 5, 0), (150002, 39, 10, 0), (150002, 41, 1, 0);
INSERT INTO `inventory` (`char_id`, `nameid`, `amount`, `identify`) VALUES (150002, 909, 5, 1), (150002, 501, 3, 1);
INSERT INTO `sc_data` (`account_id`, `char_id`, `type`, `tick`, `val1`, `val2`, `val3`, `val4`)
VALUES (2000002, 150002, 518, -1, 1, 0, 0, 0);
