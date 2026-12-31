# SDL3 is fetched and built from source (docs/9-archive/91-plans/911-implementation-prd.md §3);
# set RO_SDL3_FROM_SYSTEM=ON to use an installed SDL3 package instead.
option(RO_SDL3_FROM_SYSTEM "Use find_package(SDL3) instead of FetchContent" OFF)
if(RO_SDL3_FROM_SYSTEM)
    find_package(SDL3 REQUIRED CONFIG)
else()
    include(FetchContent)
    set(SDL_SHARED OFF CACHE BOOL "" FORCE)
    set(SDL_STATIC ON CACHE BOOL "" FORCE)
    set(SDL_TEST_LIBRARY OFF CACHE BOOL "" FORCE)
    FetchContent_Declare(SDL3
        GIT_REPOSITORY https://github.com/libsdl-org/SDL.git
        GIT_TAG release-3.4.22
        GIT_SHALLOW ON)
    FetchContent_MakeAvailable(SDL3)
endif()
find_package(OpenGL REQUIRED)
find_package(ZLIB REQUIRED)

# Sources sit in folders under src/ by area (app, net, render, world, effects,
# weather, audio, skills, sweep, control, login, locale, ui, windows; see
# docs/2-dev/21-client/212-source-layout.md). Every target here includes them as
# "folder/file.hpp" from src/.
include_directories(${CMAKE_CURRENT_SOURCE_DIR}/src)

# stb_truetype (public domain / MIT) for name and HP labels; header only.
include(FetchContent)
FetchContent_Declare(stb
    GIT_REPOSITORY https://github.com/nothings/stb.git
    GIT_TAG 6b5799bae8a1fe3792691ef4b72ae26434c3e799)
FetchContent_MakeAvailable(stb)

# dr_mp3 (public domain / MIT-0) decodes the BGM/*.mp3 background music; header
# only. Pinned to the mp3-0.7.4 tag's commit.
FetchContent_Declare(dr_libs
    GIT_REPOSITORY https://github.com/mackron/dr_libs.git
    GIT_TAG aec2dd20667f54acfdb66031217df6d240f56c52)
FetchContent_MakeAvailable(dr_libs)

add_executable(ro_client src/app/main.cpp src/app/client_options.cpp src/app/client_options.hpp src/world/world.cpp src/world/world.hpp src/world/actor_sprites.hpp src/world/item_sprites.hpp src/net/online.cpp src/net/online.hpp src/app/client_app.hpp src/app/client_app.cpp src/app/client_run.cpp src/app/client_actions.cpp src/app/client_update.cpp src/app/client_events.cpp src/app/client_snap.cpp src/world/target_snap.cpp src/world/target_snap.hpp src/render/render_world.cpp src/render/render_effects.cpp src/render/str_layout.hpp src/sweep/effect_sweep.cpp src/sweep/effect_sweep.hpp src/render/render_overlays.cpp src/render/render_windows.cpp src/render/gl.cpp src/render/gl.hpp src/render/math.hpp src/audio/audio.cpp src/audio/audio.hpp src/audio/bgm.cpp src/audio/bgm.hpp
               src/render/map_renderer.cpp src/render/map_renderer.hpp src/render/map_model_animation.cpp src/render/map_effect_model.cpp src/render/map_unit_model.cpp src/world/unit_model.cpp src/world/unit_model.hpp src/world/unit_models.hpp src/render/map_water.cpp src/render/map_water.hpp
               src/render/map_fog.cpp src/render/map_fog.hpp src/render/entity_shadow.cpp src/render/entity_shadow.hpp
               src/render/map_occluder_fade.cpp src/render/map_occluder_fade.hpp src/render/text.cpp src/render/text.hpp
               src/windows/inventory_window.cpp src/windows/inventory_window.hpp src/ui/ui.cpp src/ui/ui.hpp src/windows/status_window.cpp src/windows/status_window.hpp src/windows/skill_window.cpp src/windows/skill_window.hpp src/ui/chat_box.cpp src/ui/chat_box.hpp src/ui/hotkeys.cpp src/ui/hotkeys.hpp src/app/client_hotkeys.cpp src/ui/npc_dialog.cpp src/ui/npc_dialog.hpp src/ui/npc_markup.cpp src/ui/npc_markup.hpp src/locale/twro_text.cpp src/locale/twro_text.hpp src/effects/prim_effects.cpp src/effects/prim_effects.hpp src/windows/equip_window.cpp src/windows/equip_window.hpp src/windows/amount_prompt.cpp src/windows/amount_prompt.hpp src/ui/notice_window.cpp src/ui/notice_window.hpp src/ui/hotkey_bar.cpp src/ui/hotkey_bar.hpp src/ui/window_chrome.cpp src/ui/window_chrome.hpp src/app/client_chrome.cpp src/skills/cooldowns.cpp src/skills/cooldowns.hpp src/windows/shop_window.cpp src/windows/shop_window.hpp src/windows/party_window.cpp src/windows/party_window.hpp src/windows/trade_window.cpp src/windows/trade_window.hpp src/ui/minimap.cpp src/ui/minimap.hpp src/windows/friend_window.cpp src/windows/friend_window.hpp src/windows/guild_window.cpp src/windows/guild_window.hpp src/app/reconnect.cpp src/app/reconnect.hpp src/app/session_hud.cpp src/app/session_hud.hpp src/effects/func_effects.cpp src/effects/func_effects.hpp src/effects/track_effects.cpp src/effects/track_effects.hpp src/windows/family_data.cpp src/windows/family_data.hpp
               src/windows/memorial_data.cpp src/windows/memorial_data.hpp src/windows/memorial_window.cpp src/windows/memorial_window.hpp
               src/windows/bg_queue_data.cpp src/windows/bg_queue_data.hpp src/windows/bg_queue_window.cpp src/windows/bg_queue_window.hpp
               src/ui/npc_media.cpp src/ui/npc_media.hpp src/login/pincode_pad.cpp src/login/pincode_pad.hpp src/login/login_screen.cpp src/login/login_screen.hpp src/login/login_ui.cpp src/login/login_ui.hpp src/login/login_messages.cpp src/login/login_messages.hpp src/login/char_manage_ui.cpp src/login/char_manage_ui.hpp src/app/preferences.cpp src/app/preferences.hpp src/app/key_bindings.cpp src/app/key_bindings.hpp src/ui/shortcut_window.cpp src/ui/shortcut_window.hpp src/effects/body_effects.cpp src/effects/body_effects.hpp src/effects/level99_bubble.cpp src/effects/level99_bubble.hpp src/effects/rsm_effects.cpp src/effects/rsm_effects.hpp src/effects/map_effects.cpp src/effects/map_effects.hpp src/weather/weather.cpp src/weather/weather.hpp src/weather/ambient.cpp src/weather/ambient.hpp src/weather/ambient_draw.cpp src/effects/screen_effects.cpp src/effects/screen_effects.hpp src/world/quad_horn.cpp src/world/quad_horn.hpp src/world/second_body.cpp src/world/second_body.hpp
               src/ui/window_data.cpp src/ui/window_data.hpp src/ui/window_context.hpp src/ui/ui_panel.cpp src/ui/ui_panel.hpp src/ui/game_windows.cpp src/ui/game_windows.hpp src/windows/quest_window.cpp src/windows/quest_window.hpp src/windows/pet_window.cpp src/windows/pet_window.hpp src/windows/homun_window.cpp src/windows/homun_window.hpp src/windows/item_pick_window.cpp src/windows/item_pick_window.hpp src/windows/settings_window.cpp src/windows/settings_window.hpp
               src/windows/mail_refine_data.cpp src/windows/mail_refine_data.hpp src/windows/mail_window.cpp src/windows/mail_window.hpp src/windows/refine_window.cpp src/windows/refine_window.hpp src/windows/mail_refine_windows.cpp src/windows/mail_refine_windows.hpp
               src/windows/shop_enchant_db.cpp src/windows/shop_enchant_db.hpp src/windows/shop_enchant_data.cpp src/windows/shop_enchant_data.hpp src/windows/shop_ui_common.hpp src/windows/cash_shop_window.cpp src/windows/cash_shop_window.hpp src/windows/enchant_window.cpp src/windows/enchant_window.hpp src/windows/laphine_window.cpp src/windows/laphine_window.hpp src/windows/cart_windows.cpp src/windows/cart_windows.hpp src/windows/shop_enchant_windows.cpp src/windows/shop_enchant_windows.hpp
                   src/locale/message_texts.cpp)
# Trait stats panel and job names (mechanics).
target_sources(ro_client PRIVATE src/windows/trait_panel.cpp src/windows/trait_panel.hpp src/locale/job_titles.cpp src/locale/job_titles.hpp)
# What twRO's tables and ro_core leave in English (docs/3-features/34-text/344-client-text.md).
target_sources(ro_client PRIVATE src/locale/fallback_names.hpp src/locale/message_texts.cpp src/locale/message_texts.hpp
               src/locale/message_texts.inc src/locale/map_titles.cpp src/locale/map_titles.hpp src/locale/network_text.cpp src/locale/network_text.hpp
               src/locale/server_words.cpp src/locale/server_words.hpp src/net/online_localize.cpp src/net/online_localize.hpp)
# Sky, night, the rain's lightning, puddles and sounds, /weather (weather-extra).
target_sources(ro_client PRIVATE src/weather/sky.cpp src/weather/sky.hpp src/weather/night.cpp src/weather/night.hpp src/weather/rain_lightning.cpp
               src/weather/rain_lightning.hpp src/weather/rain_puddles.cpp src/weather/rain_puddles.hpp src/weather/weather_sound.cpp src/weather/weather_sound.hpp
               src/weather/weather_command.cpp src/weather/weather_command.hpp src/weather/weather_extra_hooks.cpp src/weather/weather_extra_hooks.hpp)
# Soul / drain particle shapes and the arrow's flight time (effects-final).
target_sources(ro_client PRIVATE src/world/three_d_motion.cpp src/world/three_d_motion.hpp)
# Map aliases from data/resnametable.txt (pvp_y_1-1 -> prontera).
target_sources(ro_client PRIVATE src/world/map_alias.cpp src/world/map_alias.hpp src/world/goal_gats.hpp
               src/world/server_cells.cpp src/world/server_cells.hpp)
# Skill hit / release / before-hit cues and the bow's attack timing (skill-hit-items).
target_sources(ro_client PRIVATE src/skills/skill_hit_effects.cpp src/skills/skill_hit_effects.hpp)
# skill-flow: status icon column, skill damage / heal numbers, failure messages.
target_sources(ro_client PRIVATE src/skills/status_icons.cpp src/skills/status_icons.hpp src/skills/skill_flow.cpp src/skills/skill_flow.hpp)
# skill-polish: skill hit actions, cast cancel, homunculus AI.
# skill-motion: action timelines (actor_motion), their Online chains.
target_sources(ro_client PRIVATE src/world/actor_motion.cpp src/world/actor_motion.hpp src/net/online_motion.cpp)
target_sources(ro_client PRIVATE src/skills/skill_action.cpp src/skills/skill_action.hpp src/skills/skill_action_table.inc src/skills/cast_cancel.cpp
               src/skills/cast_cancel.hpp src/skills/homun_ai.cpp src/skills/homun_ai.hpp src/skills/skill_reach.hpp src/world/pvp_target.hpp src/world/look_to.hpp src/world/unit_counters.hpp src/windows/standing_resurrection.hpp src/effects/effect_path_fallback.hpp src/windows/achievement_date.hpp)
target_sources(ro_client PRIVATE src/effects/effect_row_fields.cpp src/effects/effect_row_fields.hpp)
# Item use effects by item id (generated table) and a dead unit's labels.
target_sources(ro_client PRIVATE src/effects/item_use_effects.hpp src/effects/item_use_effects_table.inc src/world/unit_labels.hpp)
target_sources(ro_client PRIVATE src/app/mouse_walk.cpp src/app/mouse_walk.hpp src/app/grid_selector.cpp src/app/grid_selector.hpp src/app/grid_selector_draw.cpp) # mouse-walk
# agent (docs/2-dev/26-agent): what a plugin host reads from the client.
target_sources(ro_client PRIVATE src/game_api/game_port.hpp src/game_api/event_feed.hpp src/game_api/unit_keys.hpp
               src/game_api/feed_writer.cpp src/game_api/feed_writer.hpp src/game_api/item_fingerprint.cpp src/game_api/item_fingerprint.hpp
               src/game_api/login_view.cpp src/game_api/login_view.hpp src/game_api/agent_catalog.cpp src/game_api/agent_catalog.hpp
               src/game_api/attack_evidence.cpp src/game_api/attack_evidence.hpp src/game_api/change_tracker.cpp src/game_api/change_tracker.hpp src/game_api/drop_owners.hpp
               src/game_api/game_facts.cpp src/game_api/game_facts.hpp src/game_api/item_records.cpp src/game_api/item_records.hpp
               src/game_api/query_params.cpp src/game_api/query_params.hpp
               src/game_api/grid_query.cpp src/game_api/grid_query.hpp src/game_api/snapshot_reader.cpp src/game_api/snapshot_reader.hpp
               src/game_api/snapshot_sections.cpp src/game_api/snapshot_queries.cpp src/game_api/snapshot_internal.hpp)
target_sources(ro_client PRIVATE src/world/mount_body.cpp src/world/mount_body.hpp src/world/all_riding_bodies.inc src/world/mount_check.cpp
               src/world/mount_check.hpp) # mounts
target_sources(ro_client PRIVATE src/world/doll_look.cpp src/world/doll_look.hpp src/world/invisible_units.hpp) # shield look, skipped part log
target_sources(ro_client PRIVATE src/world/weapon_look.cpp src/world/weapon_look.hpp src/world/cart_follow.cpp src/world/cart_follow.hpp
                         src/world/companion_follow.cpp src/world/companion_follow.hpp src/effects/effect_order.cpp src/effects/effect_order.hpp
                         src/world/damage_number.cpp src/world/damage_number.hpp src/render/render_numbers.cpp
                   src/effects/effect_order_draw.cpp)
# Homunculus / mercenary skills and orders, pet capture, auto-feed, evolution (companions).
target_sources(ro_client PRIVATE src/windows/companion_data.cpp src/windows/companion_data.hpp src/windows/companion_windows.cpp
               src/windows/companion_windows.hpp)
# Escape menu, equipment view / switch / compare / preview, skill description,
# chat tabs and settings, making lists, books (ui-equip-misc).
target_sources(ro_client PRIVATE src/windows/equip_misc_data.cpp src/windows/equip_misc_data.hpp src/windows/equip_misc_windows.cpp
               src/windows/equip_misc_windows.hpp src/windows/misc_windows.cpp src/windows/misc_windows.hpp src/ui/chat_tabs.cpp src/ui/chat_tabs.hpp)
# World map, navigation, achievements, bank, attendance, clan, reputation, Sense,
# PvP ranking, Gold PC timer, macro detector, quest helper (ui-world-info).
target_sources(ro_client PRIVATE src/windows/world_info_db.cpp src/windows/world_info_db.hpp src/windows/world_info_data.cpp
               src/windows/world_info_data.hpp src/windows/navigation.cpp src/windows/navigation.hpp src/windows/world_info_ui.cpp src/windows/world_info_ui.hpp
               src/windows/world_map_window.cpp src/windows/world_map_window.hpp src/windows/map_monsters.cpp src/windows/map_monsters.hpp
               src/windows/mob_drops.cpp src/windows/mob_drops.hpp src/windows/drop_window.cpp src/windows/drop_window.hpp
               src/windows/achievement_window.cpp src/windows/achievement_window.hpp
               src/windows/info_windows.cpp src/windows/info_windows.hpp src/windows/world_info_windows.cpp src/windows/world_info_windows.hpp
               src/windows/command_table.cpp src/windows/command_table.hpp src/windows/command_menu.cpp src/windows/command_menu.hpp)
# GPS: the button column left of the minimap and the route follower (351-gps.md).
target_sources(ro_client PRIVATE src/windows/gps.cpp src/windows/gps.hpp src/windows/gps_services.cpp
               src/windows/gps_services.hpp src/ui/minimap_column.cpp src/ui/minimap_column.hpp src/app/client_gps.cpp)
# minimap-markers: NPC, warp, MVP and mini-boss marks and their names under the mouse.
target_sources(ro_client PRIVATE src/ui/minimap_marks.cpp src/ui/minimap_marks.hpp src/app/client_minimap.cpp)
target_sources(ro_client PRIVATE src/world/mob_elements.cpp src/world/mob_elements.hpp) # element icons over monsters (339-mob-elements.md)
target_sources(ro_client PRIVATE src/ui/boss_radar.cpp src/ui/boss_radar.hpp) # boss55: ro_server's map-wide boss marks
# minimap-markers: the NPC / warp list from the NPC scripts and the Towninfo.lub town icons.
target_sources(ro_client PRIVATE src/ui/minimap_npcs.cpp src/ui/minimap_npcs.hpp)
# Announce bar, item obtain, map name, item information, whisper boxes, Private
# Airship, prompts, forging materials, slot machine (ui-partials).
target_sources(ro_client PRIVATE src/windows/item_tooltip.cpp src/windows/item_tooltip.hpp src/windows/item_source.hpp src/windows/partials_db.cpp src/windows/partials_db.hpp src/windows/partials_data.cpp src/windows/partials_data.hpp
               src/windows/partials_hud.cpp src/windows/partials_hud.hpp src/windows/partials_ui.cpp src/windows/partials_ui.hpp
               src/windows/partials_windows.cpp src/windows/partials_windows.hpp)
# BasicInfo menu, hotkey rows, drag and drop, window hints, whisper options (ui-polish).
target_sources(ro_client PRIVATE src/ui/ui_polish.cpp src/ui/ui_polish_ui.cpp src/ui/ui_polish_windows.cpp src/ui/ui_polish.hpp)
# Chat commands, warp list, progress bar, ping and messages from the coverage inventory (coverage).
target_sources(ro_client PRIVATE src/windows/coverage_extras.cpp src/windows/coverage_extras.hpp)
# Market / barter / point shops, inventory expansion and tabs, material list (shops-inv).
target_sources(ro_client PRIVATE src/windows/shops_inv_data.cpp src/windows/shops_inv_data.hpp src/windows/shops_inv_windows.cpp
               src/windows/shops_inv_windows.hpp)
# Party / guild options, context menus, chat room creation, titles, pet acts (social).
target_sources(ro_client PRIVATE src/windows/social_data.cpp src/windows/social_data.hpp src/windows/social_windows.cpp src/windows/social_windows.hpp)
# Unit effects, item skills, quest icons, hat effects, ranking names, graphics options (entity-fx).
# hd2d: HD-2D camera, GPU timing (docs/3-features/31-render/311-hd2d.md).
target_sources(ro_client PRIVATE src/world/camera_rig.cpp src/world/camera_rig.hpp src/app/client_camera.cpp src/render/gpu_timer.cpp src/render/gpu_timer.hpp)
target_sources(ro_client PRIVATE src/world/line_of_sight.cpp src/world/line_of_sight.hpp)
target_sources(ro_client PRIVATE src/world/scene_clock.hpp src/world/scene_ticks.hpp src/world/camera_matrices.hpp)
target_sources(ro_client PRIVATE src/effects/entity_fx.cpp src/effects/entity_fx.hpp src/effects/rank_names.cpp src/effects/rank_names.hpp src/render/graphics_option.cpp src/render/graphics_option.hpp src/render/graphics_option_window.cpp src/render/graphics_option_tables.hpp src/render/post_process.cpp src/render/post_process.hpp)
# Supersampling: the world drawn bigger and averaged down (hd-render).
target_sources(ro_client PRIVATE src/render/supersample.cpp src/render/supersample.hpp src/render/supersample_plan.hpp)
# Pet talk and the server clock (final-polish).
target_sources(ro_client PRIVATE src/windows/pet_talk.cpp src/windows/pet_talk.hpp src/net/server_clock.cpp src/net/server_clock.hpp)
# Interface scale for high-DPI screens (dpi-scale).
target_sources(ro_client PRIVATE src/ui/ui_scale.cpp src/ui/ui_scale.hpp)
# HD texture packs: assets/hd/*.grf read first for map textures (313-hd-texture-pack.md).
target_sources(ro_client PRIVATE src/app/hd_pack.cpp src/app/hd_pack.hpp src/world/renderer_swap.hpp)
# RSW ambient sounds (ambient-uv).
target_sources(ro_client PRIVATE src/audio/ambient_sound.cpp src/audio/ambient_sound.hpp)
# fx-proc: effects drawn in code after rustnarok-client
set(RO_FX_PRIMS src/effects/fx_proc_types.hpp src/effects/fx_prims/all.cpp src/effects/fx_prims/all.hpp
    src/effects/fx_prims/group_a.cpp src/effects/fx_prims/group_a.hpp src/effects/fx_prims/group_b.cpp src/effects/fx_prims/group_b.hpp
    src/effects/fx_prims/group_c.cpp src/effects/fx_prims/group_c.hpp src/effects/fx_prims/group_d.cpp src/effects/fx_prims/group_e.hpp src/effects/fx_prims/group_e.cpp src/effects/fx_prims/group_d.hpp
    src/effects/fx_prims/group_f.cpp src/effects/fx_prims/group_f.hpp
    src/effects/fx_prims/group_g.cpp src/effects/fx_prims/group_g.hpp
    src/effects/fx_prims/group_h.cpp src/effects/fx_prims/group_h.hpp
    src/effects/fx_prims/group_i.cpp src/effects/fx_prims/group_i.hpp)
target_sources(ro_client PRIVATE src/effects/fx_procedural.cpp src/effects/fx_procedural.hpp src/effects/body_glow.cpp src/effects/body_glow.hpp
               src/render/render_effects_procedural.cpp ${RO_FX_PRIMS})
# --skill-sweep: every job's skills cast one by one, with screenshots (skill-sweep).
target_sources(ro_client PRIVATE src/sweep/skill_sweep_plan.cpp src/sweep/skill_sweep_plan.hpp src/sweep/skill_sweep.cpp src/sweep/skill_sweep.hpp
               src/app/client_skill_sweep.cpp src/sweep/skill_sweep_combo.cpp src/sweep/skill_sweep_combo.hpp src/sweep/combo_window.hpp)
# Packet ID -> handler table and the handler files online_*.cpp (refactor stage B).
target_sources(ro_client PRIVATE src/net/packet_dispatcher.hpp src/net/online_dispatch.cpp src/net/online_dispatch.hpp src/net/online_session.cpp src/net/online_units.cpp src/net/online_character.cpp src/net/online_items.cpp src/net/online_storage.cpp src/net/online_vending.cpp src/net/online_party.cpp src/net/online_guild.cpp src/net/online_friends.cpp src/net/online_chat.cpp src/net/online_trade.cpp src/net/online_skills.cpp src/net/online_npc.cpp) # refactor stage B: packet dispatch
target_sources(ro_client PRIVATE src/app/client_module.hpp src/app/client_modules.cpp src/app/module_check.cpp) # refactor stage C: module interface
target_sources(ro_client PRIVATE src/ui/window_layers.hpp src/ui/window_layers.cpp src/app/client_layers.cpp) # bugfix 2: window layers
target_sources(ro_client PRIVATE src/ui/scroll_bar.cpp src/ui/scroll_bar.hpp src/app/client_scrollbars.cpp) # scrollbar-drag
# The animated game cursor (cursor): CursorManager.js.
target_sources(ro_client PRIVATE src/ui/game_cursor.cpp src/ui/game_cursor.hpp src/ui/game_cursor_ui.cpp)
# ui-finish: one z-order for all windows, CLICK over the other windows' buttons, the lock-on arrow.
target_sources(ro_client PRIVATE src/ui/window_stack.hpp src/ui/window_stack.cpp src/app/client_stack.cpp src/app/client_items.cpp src/ui/game_windows_stack.cpp
               src/app/lock_on.hpp src/app/lock_on.cpp)
# control: the test control socket and event record (docs/2-dev/21-client/215-mcp-checklist.md MCP-01..10).
target_sources(ro_client PRIVATE src/control/control_json.cpp src/control/control_json.hpp src/control/control_events.cpp src/control/control_events.hpp
               src/control/control_server.cpp src/control/control_server.hpp src/app/client_control.cpp src/net/online_control.cpp)
# plugin host core (docs/2-dev/26-agent/266-plugin-ipc-protocol.md). A library, so its tests build without the
# client; whoever links it also compiles src/control/control_json.cpp.
add_library(ro_plugin_host STATIC src/plugins/plugin_host.cpp src/plugins/plugin_host.hpp src/plugins/plugin_host_core.hpp
            src/plugins/plugin_host_requests.cpp src/plugins/plugin_host_actions.cpp src/plugins/plugin_actions.cpp src/plugins/plugin_actions.hpp
            src/plugins/plugin_ledger.cpp src/plugins/plugin_ledger.hpp src/plugins/plugin_stream.cpp src/plugins/plugin_stream.hpp
            src/plugins/plugin_ui.cpp src/plugins/plugin_ui.hpp src/plugins/plugin_ipc_server.cpp src/plugins/plugin_ipc_server.hpp)
target_compile_features(ro_plugin_host PUBLIC cxx_std_20)
if(MSVC)
    target_compile_options(ro_plugin_host PRIVATE /utf-8)
endif()
if(WIN32)
    target_link_libraries(ro_plugin_host PUBLIC ws2_32)
endif()
target_link_libraries(ro_client PRIVATE ro_plugin_host)
if(WIN32)
    # dwmapi: src/app/window_view.cpp; dxgi, psapi: src/app/process_usage.cpp
    target_link_libraries(ro_client PRIVATE ws2_32 dwmapi dxgi psapi)
endif()
# plugins: manifests, child processes, permissions, the plugin window and the login consent box (262).
set(RO_PLUGIN_SHELL src/plugins/plugin_manifest.cpp src/plugins/plugin_manifest.hpp src/plugins/private_file.cpp src/plugins/private_file.hpp
    src/plugins/plugin_log.cpp src/plugins/plugin_log.hpp src/plugins/plugin_process.cpp src/plugins/plugin_process.hpp
    src/plugins/plugin_instances.cpp src/plugins/plugin_instances.hpp src/plugins/plugin_settings.cpp src/plugins/plugin_settings.hpp
    src/plugins/plugin_permissions.cpp src/plugins/plugin_permissions.hpp src/plugins/plugin_consent.cpp src/plugins/plugin_consent.hpp
    src/plugins/plugin_overlay.cpp src/plugins/plugin_overlay.hpp src/plugins/plugin_policy.cpp src/plugins/plugin_policy.hpp)
target_sources(ro_client PRIVATE ${RO_PLUGIN_SHELL} src/plugins/make_plugin_host.cpp src/plugins/make_plugin_host.hpp src/plugins/attach_host.hpp
               src/login/plugin_consent_box.cpp src/login/plugin_consent_box.hpp
               src/login/login_steps.cpp src/login/login_steps.hpp src/app/plugin_session.cpp src/app/plugin_session.hpp
               src/render/gl_census.cpp src/render/gl_census.hpp src/app/process_usage.cpp src/app/process_usage.hpp src/app/client_resources.cpp
               src/app/frame_log.cpp src/app/frame_log.hpp src/app/client_game_api.cpp src/app/client_game_api.hpp src/app/client_hands.cpp src/app/client_hands.hpp
               src/app/player_input.cpp src/app/player_input.hpp src/game_api/action_runner.cpp src/game_api/action_runner.hpp
               src/game_api/action_plans.cpp src/game_api/action_args.cpp src/game_api/action_args.hpp src/game_api/action_hands.hpp
               src/game_api/item_rules.cpp src/game_api/item_rules.hpp
               src/game_api/client_game_port.cpp src/game_api/client_game_port.hpp src/game_api/scene_serials.hpp
               src/render/plugin_overlay_draw.cpp src/render/plugin_overlay_draw.hpp
               src/plugins/plugin_keys.cpp src/plugins/plugin_keys.hpp src/windows/plugin_ui_window.cpp src/windows/plugin_ui_window.hpp)
target_include_directories(ro_client SYSTEM PRIVATE ${stb_SOURCE_DIR} ${dr_libs_SOURCE_DIR})
target_link_libraries(ro_client PRIVATE ro_core SDL3::SDL3 OpenGL::GL)
target_link_libraries(ro_client PRIVATE ZLIB::ZLIB)
# Remade 3D cities (../ro_city).
target_sources(ro_client PRIVATE src/render/map_city.cpp src/render/map_city.hpp src/render/background_reader.hpp
               src/render/recent_cache.hpp src/render/doll_pictures.hpp src/render/image_key.hpp src/render/image_textures.hpp src/world/map_cache.hpp src/ui/chat_wrap.hpp
               src/app/frame_pace.hpp src/app/window_view.cpp src/app/window_view.hpp
               src/weather/city_sky.cpp src/weather/city_sky.hpp)
target_link_libraries(ro_client PRIVATE ro_city)
if(MSVC)
    target_compile_options(ro_client PRIVATE /utf-8)
endif()
ro_install_program(ro_client)

# Manual background music check (ro_client/tests/bgm_probe.cpp); needs a sound
# device and the installed client's BGM folder, so it is not a CTest test.
if(BUILD_TESTING)
    add_executable(ro_bgm_probe tests/bgm_probe.cpp src/audio/bgm.cpp src/audio/bgm.hpp)
    target_include_directories(ro_bgm_probe SYSTEM PRIVATE ${dr_libs_SOURCE_DIR})
    target_link_libraries(ro_bgm_probe PRIVATE ro_core SDL3::SDL3)

    # /weather parsing and the lightning bolt raster (no window needed).
    add_executable(ro_weather_extra_test tests/weather_extra_test.cpp src/weather/weather_command.cpp src/weather/rain_lightning.cpp
                   src/weather/weather_sound.cpp src/render/gl.cpp)
    target_link_libraries(ro_weather_extra_test PRIVATE SDL3::SDL3 OpenGL::GL)
    target_compile_features(ro_weather_extra_test PRIVATE cxx_std_20)
    if(MSVC)
        target_compile_options(ro_weather_extra_test PRIVATE /utf-8)
    endif()
    add_test(NAME ro_weather_extra_test COMMAND ro_weather_extra_test)

    # The level 99 aura and /aura changes (body_effects.hpp; no window needed).
    add_executable(ro_body_effects_test tests/body_effects_test.cpp src/effects/body_effects.cpp src/world/second_body.cpp src/render/gl.cpp)
    target_link_libraries(ro_body_effects_test PRIVATE ro_core SDL3::SDL3 OpenGL::GL)
    target_compile_features(ro_body_effects_test PRIVATE cxx_std_20)
    if(MSVC)
        target_compile_options(ro_body_effects_test PRIVATE /utf-8)
    endif()
    add_test(NAME ro_body_effects_test COMMAND ro_body_effects_test)

    # Preferences file and custom shortcuts (char-manage; no window needed).
    add_executable(ro_preferences_test tests/preferences_test.cpp src/app/preferences.cpp src/app/key_bindings.cpp)
    target_include_directories(ro_preferences_test SYSTEM PRIVATE ${stb_SOURCE_DIR})
    target_link_libraries(ro_preferences_test PRIVATE ro_core SDL3::SDL3)
    if(MSVC)
        target_compile_options(ro_preferences_test PRIVATE /utf-8)
    endif()
    add_test(NAME ro_preferences_test COMMAND ro_preferences_test)
    # twRO Chinese names and dialogue (twro_text.tsv lookup).
    add_executable(ro_twro_text_test tests/twro_text_test.cpp src/locale/twro_text.cpp)
    target_compile_features(ro_twro_text_test PRIVATE cxx_std_20)
    if(MSVC)
        target_compile_options(ro_twro_text_test PRIVATE /utf-8)
    endif()
    add_test(NAME ro_twro_text_test COMMAND ro_twro_text_test)
    # What twRO's message table and ro_core leave in English, and the fallback names.
    add_executable(ro_client_text_test tests/client_text_test.cpp src/locale/message_texts.cpp src/locale/network_text.cpp
                   src/locale/server_words.cpp src/locale/map_titles.cpp src/locale/twro_text.cpp src/locale/job_titles.cpp)
    target_include_directories(ro_client_text_test PRIVATE src)
    target_link_libraries(ro_client_text_test PRIVATE ro_core)
    target_compile_features(ro_client_text_test PRIVATE cxx_std_20)
    if(WIN32)
        target_link_libraries(ro_client_text_test PRIVATE ws2_32)
    endif()
    if(MSVC)
        target_compile_options(ro_client_text_test PRIVATE /utf-8)
    endif()
    add_test(NAME ro_client_text_test COMMAND ro_client_text_test)
    # Recorded NPC dialogue through the table: what stays English (run by hand).
    add_executable(ro_twro_text_replay tests/twro_text_replay.cpp src/locale/twro_text.cpp)
    target_compile_features(ro_twro_text_replay PRIVATE cxx_std_20)
    target_include_directories(ro_twro_text_replay PRIVATE src)
    if(MSVC)
        target_compile_options(ro_twro_text_replay PRIVATE /utf-8)
    endif()
    # window-alpha: window backgrounds see-through, text and frames opaque (ui.hpp).
    add_executable(ro_window_alpha_test tests/window_alpha_test.cpp src/ui/ui_scale.cpp src/ui/ui.cpp src/render/text.cpp)
    target_include_directories(ro_window_alpha_test SYSTEM PRIVATE ${stb_SOURCE_DIR})
    target_link_libraries(ro_window_alpha_test PRIVATE ro_core SDL3::SDL3)
    if(MSVC)
        target_compile_options(ro_window_alpha_test PRIVATE /utf-8)
    endif()
    add_test(NAME ro_window_alpha_test COMMAND ro_window_alpha_test)
    # round-corners: window corners cut like twRO's window pieces, neon outline round the cut.
    add_executable(ro_round_corners_test tests/round_corners_test.cpp src/ui/ui_scale.cpp src/ui/ui.cpp
                   src/render/text.cpp src/ui/window_chrome.cpp)
    target_include_directories(ro_round_corners_test SYSTEM PRIVATE ${stb_SOURCE_DIR})
    target_link_libraries(ro_round_corners_test PRIVATE ro_core SDL3::SDL3)
    if(MSVC)
        target_compile_options(ro_round_corners_test PRIVATE /utf-8)
    endif()
    add_test(NAME ro_round_corners_test COMMAND ro_round_corners_test)
    # Interface scale: setting, window size, mouse coordinates, sharper copies (dpi-scale).
    add_executable(ro_dpi_scale_test tests/dpi_scale_test.cpp src/ui/ui_scale.cpp src/ui/ui.cpp src/render/text.cpp
                   src/app/preferences.cpp src/app/key_bindings.cpp)
    target_include_directories(ro_dpi_scale_test SYSTEM PRIVATE ${stb_SOURCE_DIR})
    target_link_libraries(ro_dpi_scale_test PRIVATE ro_core SDL3::SDL3)
    if(MSVC)
        target_compile_options(ro_dpi_scale_test PRIVATE /utf-8)
    endif()
    add_test(NAME ro_dpi_scale_test COMMAND ro_dpi_scale_test)
    # scrollbar-drag: thumb geometry, drag and page maths (ui/scroll_bar.hpp).
    add_executable(ro_scroll_bar_test tests/scroll_bar_test.cpp src/ui/scroll_bar.cpp)
    target_compile_features(ro_scroll_bar_test PRIVATE cxx_std_20)
    target_include_directories(ro_scroll_bar_test PRIVATE src)
    if(MSVC)
        target_compile_options(ro_scroll_bar_test PRIVATE /utf-8)
    endif()
    add_test(NAME ro_scroll_bar_test COMMAND ro_scroll_bar_test)
    # hd2d: HD-2D camera damping, snap, dialog close-up, shake, field of view (camera_rig.hpp).
    add_executable(ro_camera_rig_test tests/camera_rig_test.cpp src/world/camera_rig.cpp)
    target_compile_features(ro_camera_rig_test PRIVATE cxx_std_20)
    target_include_directories(ro_camera_rig_test PRIVATE src)
    if(MSVC)
        target_compile_options(ro_camera_rig_test PRIVATE /utf-8)
    endif()
    add_test(NAME ro_camera_rig_test COMMAND ro_camera_rig_test)
    # hd2d phase 2: ambient dust and sunbeams (weather/ambient.hpp).
    add_executable(ro_ambient_test tests/ambient_test.cpp src/weather/ambient.cpp)
    target_compile_features(ro_ambient_test PRIVATE cxx_std_20)
    target_include_directories(ro_ambient_test PRIVATE src)
    target_link_libraries(ro_ambient_test PRIVATE ro_core)
    if(MSVC)
        target_compile_options(ro_ambient_test PRIVATE /utf-8)
    endif()
    add_test(NAME ro_ambient_test COMMAND ro_ambient_test)
    # hd2d phase 2: depth of field numbers (dof_math.hpp).
    add_executable(ro_dof_math_test tests/dof_math_test.cpp)
    target_compile_features(ro_dof_math_test PRIVATE cxx_std_20)
    target_include_directories(ro_dof_math_test PRIVATE src)
    if(MSVC)
        target_compile_options(ro_dof_math_test PRIVATE /utf-8)
    endif()
    add_test(NAME ro_dof_math_test COMMAND ro_dof_math_test)
    # hd2d: segment against the placed map models for the dialog close-up (line_of_sight.hpp).
    add_executable(ro_line_of_sight_test tests/line_of_sight_test.cpp src/world/line_of_sight.cpp)
    target_compile_features(ro_line_of_sight_test PRIVATE cxx_std_20)
    target_include_directories(ro_line_of_sight_test PRIVATE src)
    if(MSVC)
        target_compile_options(ro_line_of_sight_test PRIVATE /utf-8)
    endif()
    add_test(NAME ro_line_of_sight_test COMMAND ro_line_of_sight_test)
    # Right-button camera tilt: Shift drag, Shift wheel, limits (camera_tilt.hpp).
    add_executable(ro_camera_tilt_test tests/camera_tilt_test.cpp)
    target_compile_features(ro_camera_tilt_test PRIVATE cxx_std_20)
    if(MSVC)
        target_compile_options(ro_camera_tilt_test PRIVATE /utf-8)
    endif()
    add_test(NAME ro_camera_tilt_test COMMAND ro_camera_tilt_test)
    # Control input mouse steps: buttons, relative motion, held mods (control/mouse_plan.hpp).
    add_executable(ro_mouse_plan_test tests/mouse_plan_test.cpp)
    target_compile_features(ro_mouse_plan_test PRIVATE cxx_std_20)
    target_include_directories(ro_mouse_plan_test PRIVATE src)
    if(MSVC)
        target_compile_options(ro_mouse_plan_test PRIVATE /utf-8)
    endif()
    add_test(NAME ro_mouse_plan_test COMMAND ro_mouse_plan_test)
    # clientfix A: walk into range before a ground skill (skills/skill_reach.hpp).
    add_executable(ro_skill_reach_test tests/skill_reach_test.cpp)
    target_link_libraries(ro_skill_reach_test PRIVATE ro_core)
    target_compile_features(ro_skill_reach_test PRIVATE cxx_std_20)
    target_include_directories(ro_skill_reach_test PRIVATE src)
    if(MSVC)
        target_compile_options(ro_skill_reach_test PRIVATE /utf-8)
    endif()
    add_test(NAME ro_skill_reach_test COMMAND ro_skill_reach_test)
    # clientfix D: who a click on a player attacks (world/pvp_target.hpp).
    add_executable(ro_pvp_target_test tests/pvp_target_test.cpp)
    target_compile_features(ro_pvp_target_test PRIVATE cxx_std_20)
    target_include_directories(ro_pvp_target_test PRIVATE src)
    if(MSVC)
        target_compile_options(ro_pvp_target_test PRIVATE /utf-8)
    endif()
    add_test(NAME ro_pvp_target_test COMMAND ro_pvp_target_test)
    # target-snap: the click / aim magnet, the steady box, /snap and /itemsnap (world/target_snap.hpp).
    add_executable(ro_target_snap_test tests/target_snap_test.cpp src/world/target_snap.cpp)
    target_compile_features(ro_target_snap_test PRIVATE cxx_std_20)
    target_include_directories(ro_target_snap_test PRIVATE src)
    if(MSVC)
        target_compile_options(ro_target_snap_test PRIVATE /utf-8)
    endif()
    add_test(NAME ro_target_snap_test COMMAND ro_target_snap_test)
    # sit-turn: a ground click while sitting or with Shift turns the hero (world/look_to.hpp).
    add_executable(ro_look_to_test tests/look_to_test.cpp)
    target_compile_features(ro_look_to_test PRIVATE cxx_std_20)
    target_include_directories(ro_look_to_test PRIVATE src)
    if(MSVC)
        target_compile_options(ro_look_to_test PRIVATE /utf-8)
    endif()
    add_test(NAME ro_look_to_test COMMAND ro_look_to_test)
    # Summon HP bars, Shadow Scars and the standing resurrection button
    # (world/unit_counters.hpp, windows/standing_resurrection.hpp).
    add_executable(ro_unit_counters_test tests/unit_counters_test.cpp)
    target_compile_features(ro_unit_counters_test PRIVATE cxx_std_20)
    target_include_directories(ro_unit_counters_test PRIVATE src)
    target_link_libraries(ro_unit_counters_test PRIVATE ro_core)
    if(MSVC)
        target_compile_options(ro_unit_counters_test PRIVATE /utf-8)
    endif()
    add_test(NAME ro_unit_counters_test COMMAND ro_unit_counters_test)
    # clientfix C: effect files twRO keeps under another path (effects/effect_path_fallback.hpp).
    add_executable(ro_effect_path_fallback_test tests/effect_path_fallback_test.cpp)
    target_compile_features(ro_effect_path_fallback_test PRIVATE cxx_std_20)
    target_include_directories(ro_effect_path_fallback_test PRIVATE src)
    if(MSVC)
        target_compile_options(ro_effect_path_fallback_test PRIVATE /utf-8)
    endif()
    add_test(NAME ro_effect_path_fallback_test COMMAND ro_effect_path_fallback_test)
    add_executable(ro_achievement_date_test tests/achievement_date_test.cpp)
    target_compile_features(ro_achievement_date_test PRIVATE cxx_std_20)
    target_include_directories(ro_achievement_date_test PRIVATE src)
    if (MSVC)
        target_compile_options(ro_achievement_date_test PRIVATE /utf-8)
    endif()
    add_test(NAME ro_achievement_date_test COMMAND ro_achievement_date_test)
    # Map change: never a null renderer after a failed load (world/renderer_swap.hpp).
    add_executable(ro_renderer_swap_test tests/renderer_swap_test.cpp)
    target_compile_features(ro_renderer_swap_test PRIVATE cxx_std_20)
    target_include_directories(ro_renderer_swap_test PRIVATE src)
    if(MSVC)
        target_compile_options(ro_renderer_swap_test PRIVATE /utf-8)
    endif()
    add_test(NAME ro_renderer_swap_test COMMAND ro_renderer_swap_test)
    # Monsters' bodies and effect sprites kept for some maps (world/map_cache.hpp).
    add_executable(ro_map_cache_test tests/map_cache_test.cpp)
    target_compile_features(ro_map_cache_test PRIVATE cxx_std_20)
    target_include_directories(ro_map_cache_test PRIVATE src)
    if(MSVC)
        target_compile_options(ro_map_cache_test PRIVATE /utf-8)
    endif()
    add_test(NAME ro_map_cache_test COMMAND ro_map_cache_test)

    # The chat box's line breaks (ui/chat_wrap.hpp).
    add_executable(ro_chat_wrap_test tests/chat_wrap_test.cpp src/render/text.cpp)
    target_compile_features(ro_chat_wrap_test PRIVATE cxx_std_20)
    target_include_directories(ro_chat_wrap_test PRIVATE src)
    target_include_directories(ro_chat_wrap_test SYSTEM PRIVATE ${stb_SOURCE_DIR})
    target_link_libraries(ro_chat_wrap_test PRIVATE ro_core)
    if(MSVC)
        target_compile_options(ro_chat_wrap_test PRIVATE /utf-8)
    endif()
    add_test(NAME ro_chat_wrap_test COMMAND ro_chat_wrap_test)

    # Pictures and labels kept while they are used (render/recent_cache.hpp, render/image_key.hpp).
    add_executable(ro_recent_cache_test tests/recent_cache_test.cpp)
    target_compile_features(ro_recent_cache_test PRIVATE cxx_std_20)
    target_include_directories(ro_recent_cache_test PRIVATE src)
    if(MSVC)
        target_compile_options(ro_recent_cache_test PRIVATE /utf-8)
    endif()
    add_test(NAME ro_recent_cache_test COMMAND ro_recent_cache_test)

    # The composed pictures that units with the same doll share (render/doll_pictures.hpp).
    add_executable(ro_doll_pictures_test tests/doll_pictures_test.cpp)
    target_compile_features(ro_doll_pictures_test PRIVATE cxx_std_20)
    target_include_directories(ro_doll_pictures_test PRIVATE src)
    target_link_libraries(ro_doll_pictures_test PRIVATE ro_core)
    if(MSVC)
        target_compile_options(ro_doll_pictures_test PRIVATE /utf-8)
    endif()
    add_test(NAME ro_doll_pictures_test COMMAND ro_doll_pictures_test)

    # How often a window that is played, beside others or hidden goes on and is drawn (app/frame_pace.hpp).
    add_executable(ro_frame_pace_test tests/frame_pace_test.cpp)
    target_compile_features(ro_frame_pace_test PRIVATE cxx_std_20)
    target_include_directories(ro_frame_pace_test PRIVATE src)
    if(MSVC)
        target_compile_options(ro_frame_pace_test PRIVATE /utf-8)
    endif()
    add_test(NAME ro_frame_pace_test COMMAND ro_frame_pace_test)

    # A map left before its remade city is read (render/background_reader.hpp).
    add_executable(ro_background_reader_test tests/background_reader_test.cpp)
    target_compile_features(ro_background_reader_test PRIVATE cxx_std_20)
    target_include_directories(ro_background_reader_test PRIVATE src)
    if(MSVC)
        target_compile_options(ro_background_reader_test PRIVATE /utf-8)
    endif()
    add_test(NAME ro_background_reader_test COMMAND ro_background_reader_test)
    # Item use effects by item id and a dead unit's labels (item_use_effects.hpp, unit_labels.hpp).
    add_executable(ro_item_use_effect_test tests/item_use_effect_test.cpp)
    target_compile_features(ro_item_use_effect_test PRIVATE cxx_std_20)
    target_include_directories(ro_item_use_effect_test PRIVATE src)
    if(MSVC)
        target_compile_options(ro_item_use_effect_test PRIVATE /utf-8)
    endif()
    add_test(NAME ro_item_use_effect_test COMMAND ro_item_use_effect_test)
    # Emotion bubble anchor over the feet (emotion_anchor.hpp).
    add_executable(ro_emotion_anchor_test tests/emotion_anchor_test.cpp)
    target_compile_features(ro_emotion_anchor_test PRIVATE cxx_std_20)
    if(MSVC)
        target_compile_options(ro_emotion_anchor_test PRIVATE /utf-8)
    endif()
    add_test(NAME ro_emotion_anchor_test COMMAND ro_emotion_anchor_test)
    # float57: a dying unit's label height and the hit / death timing (head_anchor.hpp, hit_timing.hpp).
    add_executable(ro_head_anchor_test tests/head_anchor_test.cpp)
    target_include_directories(ro_head_anchor_test PRIVATE src)
    target_compile_features(ro_head_anchor_test PRIVATE cxx_std_20)
    if(MSVC)
        target_compile_options(ro_head_anchor_test PRIVATE /utf-8)
    endif()
    add_test(NAME ro_head_anchor_test COMMAND ro_head_anchor_test)
    # Map drawing helpers: fog table, map aliases per VFS, bad fonts and text sizes (review fixes).
    add_executable(ro_render_map_test tests/render_map_test.cpp src/render/map_fog.cpp src/world/map_alias.cpp src/render/text.cpp
                   src/ui/ui_scale.cpp src/ui/ui.cpp src/app/preferences.cpp src/app/key_bindings.cpp)
    target_include_directories(ro_render_map_test SYSTEM PRIVATE ${stb_SOURCE_DIR})
    target_link_libraries(ro_render_map_test PRIVATE ro_core SDL3::SDL3)
    if(MSVC)
        target_compile_options(ro_render_map_test PRIVATE /utf-8)
    endif()
    add_test(NAME ro_render_map_test COMMAND ro_render_map_test)
    # 318-gr2.md: Granny model axes, facing and texture grouping.
    add_executable(ro_unit_model_test tests/unit_model_test.cpp src/world/unit_model.cpp)
    target_link_libraries(ro_unit_model_test PRIVATE ro_core)
    if(MSVC)
        target_compile_options(ro_unit_model_test PRIVATE /utf-8)
    endif()
    add_test(NAME ro_unit_model_test COMMAND ro_unit_model_test)
    # hotkeys: chat history, chat height cycle, macros / flags, screenshot names,
    # shortcut matching (docs/3-features/35-movement/354-hotkeys.md).
    add_executable(ro_hotkeys_test tests/hotkeys_test.cpp src/ui/hotkeys.cpp src/ui/ui_panel.cpp src/ui/ui_scale.cpp src/ui/ui.cpp
                   src/render/text.cpp src/app/preferences.cpp src/app/key_bindings.cpp src/ui/shortcut_window.cpp)
    target_include_directories(ro_hotkeys_test SYSTEM PRIVATE ${stb_SOURCE_DIR})
    target_link_libraries(ro_hotkeys_test PRIVATE ro_core SDL3::SDL3)
    if(MSVC)
        target_compile_options(ro_hotkeys_test PRIVATE /utf-8)
    endif()
    add_test(NAME ro_hotkeys_test COMMAND ro_hotkeys_test)
    # Skill descriptions: unlisted skill rows and picks, the hotkey bar tooltip
    # (docs/3-features/32-skills/326-skill-description.md).
    add_executable(ro_skill_desc_test tests/skill_desc_test.cpp src/windows/skill_window.cpp src/ui/hotkey_bar.cpp
                   src/ui/scroll_bar.cpp src/ui/ui_scale.cpp src/ui/ui.cpp src/render/text.cpp)
    target_include_directories(ro_skill_desc_test SYSTEM PRIVATE ${stb_SOURCE_DIR})
    target_link_libraries(ro_skill_desc_test PRIVATE ro_core SDL3::SDL3)
    if(MSVC)
        target_compile_options(ro_skill_desc_test PRIVATE /utf-8)
    endif()
    add_test(NAME ro_skill_desc_test COMMAND ro_skill_desc_test)
    # Hotkey drops, title hints, whisper box choice, refine timing (ui-polish).
    add_executable(ro_ui_polish_test tests/ui_polish_test.cpp src/ui/ui_polish.cpp src/app/preferences.cpp src/app/key_bindings.cpp)
    target_include_directories(ro_ui_polish_test SYSTEM PRIVATE ${stb_SOURCE_DIR})
    target_link_libraries(ro_ui_polish_test PRIVATE ro_core SDL3::SDL3)
    if(MSVC)
        target_compile_options(ro_ui_polish_test PRIVATE /utf-8)
    endif()
    add_test(NAME ro_ui_polish_test COMMAND ro_ui_polish_test)
    # Soul / drain shapes and arrow flight times (ThreeDEffect.js, ArrowFlight.js).
    add_executable(ro_three_d_motion_test tests/three_d_motion_test.cpp src/world/three_d_motion.cpp)
    target_compile_features(ro_three_d_motion_test PRIVATE cxx_std_20)
    add_test(NAME ro_three_d_motion_test COMMAND ro_three_d_motion_test)
    # Skill hit cues and bow timing (Entity.js, EffectManager.js, ArrowFlight.js).
    add_executable(ro_skill_hit_effects_test tests/skill_hit_effects_test.cpp src/skills/skill_hit_effects.cpp)
    target_link_libraries(ro_skill_hit_effects_test PRIVATE ro_core)
    target_compile_features(ro_skill_hit_effects_test PRIVATE cxx_std_20)
    add_test(NAME ro_skill_hit_effects_test COMMAND ro_skill_hit_effects_test)
    # skill-flow: StatusIcons.js layout / pie, Entity.js skill numbers, Skill.js failure rows.
    add_executable(ro_skill_flow_test tests/skill_flow_test.cpp src/skills/status_icons.cpp src/skills/skill_flow.cpp)
    target_link_libraries(ro_skill_flow_test PRIVATE ro_core)
    target_compile_features(ro_skill_flow_test PRIVATE cxx_std_20)
    add_test(NAME ro_skill_flow_test COMMAND ro_skill_flow_test)
    # EffectTable row fields (TwoDEffect.js, Cylinder.js, EntityAttachments.js).
    add_executable(ro_effect_row_fields_test tests/effect_row_fields_test.cpp src/effects/effect_row_fields.cpp)
    target_link_libraries(ro_effect_row_fields_test PRIVATE ro_core)
    target_compile_features(ro_effect_row_fields_test PRIVATE cxx_std_20)
    add_test(NAME ro_effect_row_fields_test COMMAND ro_effect_row_fields_test)
    # Weapon looks, the cart's follow step, effect row order fields (render-gaps).
    add_executable(ro_render_gaps_test tests/render_gaps_test.cpp src/world/weapon_look.cpp src/skills/skill_hit_effects.cpp
                   src/world/cart_follow.cpp src/effects/effect_order.cpp)
    target_link_libraries(ro_render_gaps_test PRIVATE ro_core SDL3::SDL3)
    if(MSVC)
        target_compile_options(ro_render_gaps_test PRIVATE /utf-8)
    endif()
    target_compile_features(ro_render_gaps_test PRIVATE cxx_std_20)
    add_test(NAME ro_render_gaps_test COMMAND ro_render_gaps_test)
    # The numbers over who is hit or healed.
    add_executable(ro_damage_number_test tests/damage_number_test.cpp src/world/damage_number.cpp)
    target_link_libraries(ro_damage_number_test PRIVATE ro_core)
    target_include_directories(ro_damage_number_test PRIVATE src)
    if(MSVC)
        target_compile_options(ro_damage_number_test PRIVATE /utf-8)
    endif()
    target_compile_features(ro_damage_number_test PRIVATE cxx_std_20)
    add_test(NAME ro_damage_number_test COMMAND ro_damage_number_test)
    # The falcon and the warg beside their owner.
    add_executable(ro_companion_follow_test tests/companion_follow_test.cpp src/world/companion_follow.cpp
                   src/world/cart_follow.cpp)
    target_include_directories(ro_companion_follow_test PRIVATE src)
    if(MSVC)
        target_compile_options(ro_companion_follow_test PRIVATE /utf-8)
    endif()
    target_compile_features(ro_companion_follow_test PRIVATE cxx_std_20)
    add_test(NAME ro_companion_follow_test COMMAND ro_companion_follow_test)
    # Shield looks sent as item IDs, skipped part log once (doll_look).
    add_executable(ro_doll_look_test tests/doll_look_test.cpp src/world/doll_look.cpp)
    target_link_libraries(ro_doll_look_test PRIVATE ro_core)
    target_compile_features(ro_doll_look_test PRIVATE cxx_std_20)
    add_test(NAME ro_doll_look_test COMMAND ro_doll_look_test)
    # Units with no body sprite: warps, hidden NPCs (invisible_units).
    add_executable(ro_invisible_units_test tests/invisible_units_test.cpp)
    target_compile_features(ro_invisible_units_test PRIVATE cxx_std_20)
    add_test(NAME ro_invisible_units_test COMMAND ro_invisible_units_test)
    # Skill hit actions, cast cancel, homunculus AI (skill-polish).
    add_executable(ro_skill_polish_test tests/skill_polish_test.cpp src/skills/skill_action.cpp src/world/actor_motion.cpp src/skills/cast_cancel.cpp
                   src/effects/effect_order.cpp src/skills/homun_ai.cpp)
    target_link_libraries(ro_skill_polish_test PRIVATE ro_core SDL3::SDL3)
    if(MSVC)
        target_compile_options(ro_skill_polish_test PRIVATE /utf-8)
    endif()
    target_compile_features(ro_skill_polish_test PRIVATE cxx_std_20)
    add_test(NAME ro_skill_polish_test COMMAND ro_skill_polish_test)
    # Action timelines and skill action chains (skill-motion).
    add_executable(ro_skill_motion_test tests/skill_motion_test.cpp src/skills/skill_action.cpp src/world/actor_motion.cpp)
    if(MSVC)
        target_compile_options(ro_skill_motion_test PRIVATE /utf-8)
    endif()
    target_compile_features(ro_skill_motion_test PRIVATE cxx_std_20)
    add_test(NAME ro_skill_motion_test COMMAND ro_skill_motion_test)
    # Chat commands and packets added by the coverage inventory (coverage).
    add_executable(ro_coverage_extras_test tests/coverage_extras_test.cpp src/windows/coverage_extras.cpp src/locale/map_titles.cpp src/effects/rank_names.cpp)
    target_link_libraries(ro_coverage_extras_test PRIVATE ro_core)
    if(MSVC)
        target_compile_options(ro_coverage_extras_test PRIVATE /utf-8)
    endif()
    target_compile_features(ro_coverage_extras_test PRIVATE cxx_std_20)
    add_test(NAME ro_coverage_extras_test COMMAND ro_coverage_extras_test)
    # Market / barter / point shop packets, expansion, tabs, materials (shops-inv).
    add_executable(ro_shops_inv_test tests/shops_inv_test.cpp src/windows/shops_inv_data.cpp)
    target_link_libraries(ro_shops_inv_test PRIVATE ro_core)
    if(MSVC)
        target_compile_options(ro_shops_inv_test PRIVATE /utf-8)
    endif()
    target_compile_features(ro_shops_inv_test PRIVATE cxx_std_20)
    add_test(NAME ro_shops_inv_test COMMAND ro_shops_inv_test)
    add_executable(ro_social_test tests/social_test.cpp src/windows/social_data.cpp src/windows/item_tooltip.cpp)
    target_link_libraries(ro_social_test PRIVATE ro_core)
    if(MSVC)
        target_compile_options(ro_social_test PRIVATE /utf-8)
    endif()
    target_compile_features(ro_social_test PRIVATE cxx_std_20)
    add_test(NAME ro_social_test COMMAND ro_social_test)
    # Review fixes in gameplay data modules and windows (docs/9-archive/92-reviews/922-ro-client-fix-list-2026-12-06.md: client#29 #30 #38 #39, U1 U3).
    add_executable(ro_gameplay_fix_test tests/gameplay_fix_test.cpp src/skills/homun_ai.cpp src/windows/companion_data.cpp
                   src/windows/world_info_data.cpp src/windows/world_info_db.cpp src/locale/map_titles.cpp src/windows/world_info_ui.cpp src/ui/ui.cpp src/ui/ui_scale.cpp
                   src/render/text.cpp src/app/preferences.cpp src/app/key_bindings.cpp
                   src/locale/message_texts.cpp)
    target_include_directories(ro_gameplay_fix_test SYSTEM PRIVATE ${stb_SOURCE_DIR})
    target_link_libraries(ro_gameplay_fix_test PRIVATE ro_core SDL3::SDL3 ZLIB::ZLIB)
    if(MSVC)
        target_compile_options(ro_gameplay_fix_test PRIVATE /utf-8)
    endif()
    target_compile_features(ro_gameplay_fix_test PRIVATE cxx_std_20)
    add_test(NAME ro_gameplay_fix_test COMMAND ro_gameplay_fix_test)
    # fx-family: Endure / Soul Strike tracks, Frost Joke tables, marriage and adoption packets.
    add_executable(ro_fx_family_test tests/fx_family_test.cpp src/effects/track_effects.cpp src/windows/family_data.cpp)
    target_link_libraries(ro_fx_family_test PRIVATE ro_core)
    if(MSVC)
        target_compile_options(ro_fx_family_test PRIVATE /utf-8)
    endif()
    target_compile_features(ro_fx_family_test PRIVATE cxx_std_20)
    add_test(NAME ro_fx_family_test COMMAND ro_fx_family_test)
    # memorial: Memorial Dungeon packets, countdowns and the window's Destroy question.
    add_executable(ro_memorial_test tests/memorial_test.cpp src/windows/memorial_data.cpp src/windows/memorial_window.cpp
                   src/ui/ui_panel.cpp src/ui/ui.cpp src/ui/ui_scale.cpp src/render/text.cpp)
    target_include_directories(ro_memorial_test SYSTEM PRIVATE ${stb_SOURCE_DIR})
    target_link_libraries(ro_memorial_test PRIVATE ro_core SDL3::SDL3)
    if(MSVC)
        target_compile_options(ro_memorial_test PRIVATE /utf-8)
    endif()
    target_compile_features(ro_memorial_test PRIVATE cxx_std_20)
    add_test(NAME ro_memorial_test COMMAND ro_memorial_test)
    # bg_queue: battleground queue packets, messages and the window's questions.
    add_executable(ro_bg_queue_test tests/bg_queue_test.cpp src/windows/bg_queue_data.cpp src/windows/bg_queue_window.cpp
                   src/ui/ui_panel.cpp src/ui/ui.cpp src/ui/ui_scale.cpp src/render/text.cpp)
    target_include_directories(ro_bg_queue_test SYSTEM PRIVATE ${stb_SOURCE_DIR})
    target_link_libraries(ro_bg_queue_test PRIVATE ro_core SDL3::SDL3)
    if(MSVC)
        target_compile_options(ro_bg_queue_test PRIVATE /utf-8)
    endif()
    target_compile_features(ro_bg_queue_test PRIVATE cxx_std_20)
    add_test(NAME ro_bg_queue_test COMMAND ro_bg_queue_test)
    # fx-proc: effects drawn in code after rustnarok-client (fx_procedural.hpp, body_glow.hpp)
    add_executable(ro_fx_procedural_test tests/fx_procedural_test.cpp src/effects/fx_procedural.cpp src/effects/body_glow.cpp src/render/gl.cpp ${RO_FX_PRIMS})
    target_link_libraries(ro_fx_procedural_test PRIVATE ro_core SDL3::SDL3 OpenGL::GL)
    if(MSVC)
        target_compile_options(ro_fx_procedural_test PRIVATE /utf-8)
    endif()
    target_compile_features(ro_fx_procedural_test PRIVATE cxx_std_20)
    add_test(NAME ro_fx_procedural_test COMMAND ro_fx_procedural_test)
    add_executable(ro_fx_prims_group_a_test tests/fx_prims_group_a_test.cpp src/effects/fx_procedural.cpp src/effects/body_glow.cpp src/render/gl.cpp ${RO_FX_PRIMS})
    target_link_libraries(ro_fx_prims_group_a_test PRIVATE ro_core SDL3::SDL3 OpenGL::GL)
    if(MSVC)
        target_compile_options(ro_fx_prims_group_a_test PRIVATE /utf-8)
    endif()
    target_compile_features(ro_fx_prims_group_a_test PRIVATE cxx_std_20)
    add_test(NAME ro_fx_prims_group_a_test COMMAND ro_fx_prims_group_a_test)
    add_executable(ro_fx_prims_group_b_test tests/fx_prims_group_b_test.cpp src/effects/fx_procedural.cpp src/effects/body_glow.cpp src/render/gl.cpp ${RO_FX_PRIMS})
    target_link_libraries(ro_fx_prims_group_b_test PRIVATE ro_core SDL3::SDL3 OpenGL::GL)
    if(MSVC)
        target_compile_options(ro_fx_prims_group_b_test PRIVATE /utf-8)
    endif()
    target_compile_features(ro_fx_prims_group_b_test PRIVATE cxx_std_20)
    add_test(NAME ro_fx_prims_group_b_test COMMAND ro_fx_prims_group_b_test)
    add_executable(ro_fx_prims_group_c_test tests/fx_prims_group_c_test.cpp src/effects/fx_procedural.cpp src/effects/body_glow.cpp src/render/gl.cpp ${RO_FX_PRIMS})
    target_link_libraries(ro_fx_prims_group_c_test PRIVATE ro_core SDL3::SDL3 OpenGL::GL)
    if(MSVC)
        target_compile_options(ro_fx_prims_group_c_test PRIVATE /utf-8)
    endif()
    target_compile_features(ro_fx_prims_group_c_test PRIVATE cxx_std_20)
    add_test(NAME ro_fx_prims_group_c_test COMMAND ro_fx_prims_group_c_test)
    add_executable(ro_fx_prims_group_d_test tests/fx_prims_group_d_test.cpp src/effects/fx_procedural.cpp src/effects/body_glow.cpp src/render/gl.cpp ${RO_FX_PRIMS})
    target_link_libraries(ro_fx_prims_group_d_test PRIVATE ro_core SDL3::SDL3 OpenGL::GL)
    if(MSVC)
        target_compile_options(ro_fx_prims_group_d_test PRIVATE /utf-8)
    endif()
    target_compile_features(ro_fx_prims_group_d_test PRIVATE cxx_std_20)
    add_test(NAME ro_fx_prims_group_d_test COMMAND ro_fx_prims_group_d_test)
    # status-fx: the status looks of fx_prims/group_f.cpp
    add_executable(ro_fx_prims_group_f_test tests/fx_prims_group_f_test.cpp src/effects/fx_procedural.cpp src/effects/body_glow.cpp src/world/second_body.cpp src/render/gl.cpp ${RO_FX_PRIMS})
    target_link_libraries(ro_fx_prims_group_f_test PRIVATE ro_core SDL3::SDL3 OpenGL::GL)
    if(MSVC)
        target_compile_options(ro_fx_prims_group_f_test PRIVATE /utf-8)
    endif()
    target_compile_features(ro_fx_prims_group_f_test PRIVATE cxx_std_20)
    add_test(NAME ro_fx_prims_group_f_test COMMAND ro_fx_prims_group_f_test)
    # fx-proc: Cold Slower's snowflakes, fx_prims/group_g.cpp
    add_executable(ro_fx_prims_group_g_test tests/fx_prims_group_g_test.cpp src/effects/fx_procedural.cpp src/effects/body_glow.cpp src/world/second_body.cpp src/render/gl.cpp ${RO_FX_PRIMS})
    target_link_libraries(ro_fx_prims_group_g_test PRIVATE ro_core SDL3::SDL3 OpenGL::GL)
    if(MSVC)
        target_compile_options(ro_fx_prims_group_g_test PRIVATE /utf-8)
    endif()
    target_compile_features(ro_fx_prims_group_g_test PRIVATE cxx_std_20)
    add_test(NAME ro_fx_prims_group_g_test COMMAND ro_fx_prims_group_g_test)
    # fx-proc: Reverberation's rings and notes, fx_prims/group_h.cpp
    add_executable(ro_fx_prims_group_h_test tests/fx_prims_group_h_test.cpp src/effects/fx_procedural.cpp src/effects/body_glow.cpp src/world/second_body.cpp src/render/gl.cpp ${RO_FX_PRIMS})
    target_link_libraries(ro_fx_prims_group_h_test PRIVATE ro_core SDL3::SDL3 OpenGL::GL)
    if(MSVC)
        target_compile_options(ro_fx_prims_group_h_test PRIVATE /utf-8)
    endif()
    target_compile_features(ro_fx_prims_group_h_test PRIVATE cxx_std_20)
    add_test(NAME ro_fx_prims_group_h_test COMMAND ro_fx_prims_group_h_test)
    # client batch 11: Sprinkle Sand, Shadow Trampling's square, Swirling Petal's petals (group_i.hpp)
    add_executable(ro_fx_prims_group_i_test tests/fx_prims_group_i_test.cpp src/effects/fx_procedural.cpp src/effects/body_glow.cpp src/world/second_body.cpp src/render/gl.cpp ${RO_FX_PRIMS})
    target_link_libraries(ro_fx_prims_group_i_test PRIVATE ro_core SDL3::SDL3 OpenGL::GL)
    if(MSVC)
        target_compile_options(ro_fx_prims_group_i_test PRIVATE /utf-8)
    endif()
    target_compile_features(ro_fx_prims_group_i_test PRIVATE cxx_std_20)
    add_test(NAME ro_fx_prims_group_i_test COMMAND ro_fx_prims_group_i_test)
    # skill-fx: --effect-sweep (effect_sweep.hpp)
    add_executable(ro_effect_sweep_test tests/effect_sweep_test.cpp src/sweep/effect_sweep.cpp)
    target_include_directories(ro_effect_sweep_test SYSTEM PRIVATE ${stb_SOURCE_DIR})
    target_compile_features(ro_effect_sweep_test PRIVATE cxx_std_20)
    add_test(NAME ro_effect_sweep_test COMMAND ro_effect_sweep_test)
    # Entity effects, ranking names and graphics options (entity-fx).
    add_executable(ro_entity_fx_test tests/entity_fx_test.cpp src/effects/entity_fx.cpp src/effects/rank_names.cpp src/render/graphics_option.cpp src/app/preferences.cpp src/app/key_bindings.cpp)
    target_include_directories(ro_entity_fx_test SYSTEM PRIVATE ${stb_SOURCE_DIR})
    target_link_libraries(ro_entity_fx_test PRIVATE ro_core SDL3::SDL3)
    if(MSVC)
        target_compile_options(ro_entity_fx_test PRIVATE /utf-8)
    endif()
    target_compile_features(ro_entity_fx_test PRIVATE cxx_std_20)
    add_test(NAME ro_entity_fx_test COMMAND ro_entity_fx_test)
    # Pet talk, server clock, character list pages (final-polish).
    add_executable(ro_final_polish_test tests/final_polish_test.cpp src/windows/pet_talk.cpp src/net/server_clock.cpp src/windows/social_data.cpp src/windows/item_tooltip.cpp)
    target_link_libraries(ro_final_polish_test PRIVATE ro_core)
    if(MSVC)
        target_compile_options(ro_final_polish_test PRIVATE /utf-8)
    endif()
    target_compile_features(ro_final_polish_test PRIVATE cxx_std_20)
    add_test(NAME ro_final_polish_test COMMAND ro_final_polish_test)
    # Hold to walk, goal cell, camera follow, grid selector quad (mouse-walk).
    add_executable(ro_mouse_walk_test tests/mouse_walk_test.cpp src/app/mouse_walk.cpp src/app/grid_selector.cpp)
    target_link_libraries(ro_mouse_walk_test PRIVATE ro_core)
    if(MSVC)
        target_compile_options(ro_mouse_walk_test PRIVATE /utf-8)
    endif()
    target_compile_features(ro_mouse_walk_test PRIVATE cxx_std_20)
    add_test(NAME ro_mouse_walk_test COMMAND ro_mouse_walk_test)

    # gps: the GPS step machine and its Kafra and service NPC menu matching (351-gps.md).
    add_executable(ro_gps_test tests/gps_test.cpp src/windows/gps.cpp src/windows/gps_services.cpp src/windows/navigation.cpp
                   src/windows/world_info_db.cpp src/locale/map_titles.cpp src/world/map_alias.cpp src/world/server_cells.cpp
                   src/locale/message_texts.cpp)
    target_include_directories(ro_gps_test PRIVATE src)
    target_link_libraries(ro_gps_test PRIVATE ro_core)
    if(MSVC)
        target_compile_options(ro_gps_test PRIVATE /utf-8)
    endif()
    target_compile_features(ro_gps_test PRIVATE cxx_std_20)
    add_test(NAME ro_gps_test COMMAND ro_gps_test)
    # world-map-monsters: the world map's monster summary and suggested level (map_monsters.hpp).
    add_executable(ro_map_monsters_test tests/map_monsters_test.cpp src/windows/map_monsters.cpp src/windows/mob_drops.cpp src/windows/world_info_db.cpp src/locale/map_titles.cpp
                   src/locale/message_texts.cpp)
    target_include_directories(ro_map_monsters_test PRIVATE src)
    target_link_libraries(ro_map_monsters_test PRIVATE ro_core)
    if(MSVC)
        target_compile_options(ro_map_monsters_test PRIVATE /utf-8)
    endif()
    target_compile_features(ro_map_monsters_test PRIVATE cxx_std_20)
    add_test(NAME ro_map_monsters_test COMMAND ro_map_monsters_test)
    # What the monsters drop, where an item is found, the level penalty (mob_drops.hpp).
    add_executable(ro_mob_drops_test tests/mob_drops_test.cpp src/windows/mob_drops.cpp)
    target_include_directories(ro_mob_drops_test PRIVATE src)
    if(MSVC)
        target_compile_options(ro_mob_drops_test PRIVATE /utf-8)
    endif()
    target_compile_features(ro_mob_drops_test PRIVATE cxx_std_20)
    add_test(NAME ro_mob_drops_test COMMAND ro_mob_drops_test ${CMAKE_BINARY_DIR}/mob_drops.tsv)
    # minimap-markers: what the minimap marks and which mark is under the mouse (minimap_marks.hpp).
    add_executable(ro_minimap_marks_test tests/minimap_marks_test.cpp src/ui/minimap_marks.cpp src/windows/world_info_db.cpp src/locale/map_titles.cpp
                   src/locale/message_texts.cpp)
    target_include_directories(ro_minimap_marks_test PRIVATE src)
    target_link_libraries(ro_minimap_marks_test PRIVATE ro_core)
    if(MSVC)
        target_compile_options(ro_minimap_marks_test PRIVATE /utf-8)
    endif()
    target_compile_features(ro_minimap_marks_test PRIVATE cxx_std_20)
    add_test(NAME ro_minimap_marks_test COMMAND ro_minimap_marks_test)
    # boss55: ro_server's map-wide boss marks on the minimap (boss_radar.hpp).
    add_executable(ro_boss_radar_test tests/boss_radar_test.cpp src/ui/boss_radar.cpp)
    target_include_directories(ro_boss_radar_test PRIVATE src)
    target_link_libraries(ro_boss_radar_test PRIVATE ro_core)
    if(MSVC)
        target_compile_options(ro_boss_radar_test PRIVATE /utf-8)
    endif()
    target_compile_features(ro_boss_radar_test PRIVATE cxx_std_20)
    add_test(NAME ro_boss_radar_test COMMAND ro_boss_radar_test)
    # minimap-markers: the NPC / warp list from the NPC scripts, town icons, Convex Mirror name (minimap_npcs.hpp).
    add_executable(ro_minimap_npcs_test tests/minimap_npcs_test.cpp src/ui/minimap_npcs.cpp src/windows/world_info_db.cpp src/locale/map_titles.cpp
                   src/locale/twro_text.cpp
                   src/locale/message_texts.cpp)
    target_include_directories(ro_minimap_npcs_test PRIVATE src)
    target_link_libraries(ro_minimap_npcs_test PRIVATE ro_core)
    if(MSVC)
        target_compile_options(ro_minimap_npcs_test PRIVATE /utf-8)
    endif()
    target_compile_features(ro_minimap_npcs_test PRIVATE cxx_std_20)
    add_test(NAME ro_minimap_npcs_test COMMAND ro_minimap_npcs_test)
    # The command menu's table (command_table.hpp).
    add_executable(ro_command_table_test tests/command_table_test.cpp src/windows/command_table.cpp)
    target_include_directories(ro_command_table_test PRIVATE src)
    if(MSVC)
        target_compile_options(ro_command_table_test PRIVATE /utf-8)
    endif()
    target_compile_features(ro_command_table_test PRIVATE cxx_std_20)
    add_test(NAME ro_command_table_test COMMAND ro_command_table_test)
    add_executable(ro_item_tooltip_test tests/item_tooltip_test.cpp src/windows/item_tooltip.cpp)
    target_include_directories(ro_item_tooltip_test PRIVATE src)
    target_link_libraries(ro_item_tooltip_test PRIVATE ro_core)
    if(MSVC)
        target_compile_options(ro_item_tooltip_test PRIVATE /utf-8)
    endif()
    target_compile_features(ro_item_tooltip_test PRIVATE cxx_std_20)
    add_test(NAME ro_item_tooltip_test COMMAND ro_item_tooltip_test)
    # The item under the mouse in the bag / storage / cart, the trade window and panels.
    add_executable(ro_item_hover_test tests/item_hover_test.cpp src/windows/inventory_window.cpp src/windows/trade_window.cpp
                   src/windows/item_tooltip.cpp src/ui/ui_panel.cpp src/ui/scroll_bar.cpp src/ui/ui_scale.cpp src/ui/ui.cpp
                   src/render/text.cpp)
    target_include_directories(ro_item_hover_test PRIVATE src)
    target_include_directories(ro_item_hover_test SYSTEM PRIVATE ${stb_SOURCE_DIR})
    target_link_libraries(ro_item_hover_test PRIVATE ro_core SDL3::SDL3)
    if(MSVC)
        target_compile_options(ro_item_hover_test PRIVATE /utf-8)
    endif()
    add_test(NAME ro_item_hover_test COMMAND ro_item_hover_test)
    # The client's copy of the bag after identify, card and refine answers.
    add_executable(ro_bag_edit_test tests/bag_edit_test.cpp src/ui/window_data.cpp)
    target_include_directories(ro_bag_edit_test PRIVATE src)
    target_link_libraries(ro_bag_edit_test PRIVATE ro_core)
    if(MSVC)
        target_compile_options(ro_bag_edit_test PRIVATE /utf-8)
    endif()
    target_compile_features(ro_bag_edit_test PRIVATE cxx_std_20)
    add_test(NAME ro_bag_edit_test COMMAND ro_bag_edit_test)
    # shoptip56: the item under the mouse in the NPC shop, market / barter /
    # point shop and cash shop lists, for the item tooltip.
    add_executable(ro_shop_hover_test tests/shop_hover_test.cpp src/windows/shop_window.cpp
                   src/windows/shops_inv_windows.cpp src/windows/shops_inv_data.cpp src/windows/cash_shop_window.cpp
                   src/windows/shop_enchant_data.cpp src/windows/shop_enchant_db.cpp src/windows/item_tooltip.cpp
                   src/ui/ui_panel.cpp src/ui/ui_scale.cpp src/ui/ui.cpp src/ui/scroll_bar.cpp src/ui/minimap_column.cpp
                   src/render/text.cpp
                   src/locale/message_texts.cpp)
    target_include_directories(ro_shop_hover_test PRIVATE src)
    target_include_directories(ro_shop_hover_test SYSTEM PRIVATE ${stb_SOURCE_DIR})
    target_link_libraries(ro_shop_hover_test PRIVATE ro_core SDL3::SDL3)
    if(MSVC)
        target_compile_options(ro_shop_hover_test PRIVATE /utf-8)
    endif()
    target_compile_features(ro_shop_hover_test PRIVATE cxx_std_20)
    add_test(NAME ro_shop_hover_test COMMAND ro_shop_hover_test)
    # npc-menu-scroll: a long NPC menu (the free warper) shows 10 rows and scrolls.
    add_executable(ro_npc_menu_scroll_test tests/npc_menu_scroll_test.cpp src/ui/npc_dialog.cpp src/ui/npc_markup.cpp
                   src/locale/twro_text.cpp src/ui/ui_panel.cpp src/ui/ui_scale.cpp src/ui/ui.cpp src/ui/scroll_bar.cpp
                   src/ui/minimap_column.cpp src/render/text.cpp)
    target_include_directories(ro_npc_menu_scroll_test PRIVATE src)
    target_include_directories(ro_npc_menu_scroll_test SYSTEM PRIVATE ${stb_SOURCE_DIR})
    target_link_libraries(ro_npc_menu_scroll_test PRIVATE ro_core SDL3::SDL3)
    if(MSVC)
        target_compile_options(ro_npc_menu_scroll_test PRIVATE /utf-8)
    endif()
    target_compile_features(ro_npc_menu_scroll_test PRIVATE cxx_std_20)
    add_test(NAME ro_npc_menu_scroll_test COMMAND ro_npc_menu_scroll_test)
    # Guild, friends and amount box: on the screen, scrolling, up to the most they say.
    add_executable(ro_list_windows_test tests/list_windows_test.cpp src/windows/guild_window.cpp src/windows/friend_window.cpp
                   src/windows/amount_prompt.cpp src/windows/status_window.cpp src/windows/trait_panel.cpp
                   src/locale/server_words.cpp src/locale/job_titles.cpp
                   src/locale/twro_text.cpp src/ui/ui.cpp src/ui/ui_scale.cpp
                   src/ui/scroll_bar.cpp src/ui/minimap_column.cpp src/render/text.cpp)
    target_include_directories(ro_list_windows_test PRIVATE src)
    target_include_directories(ro_list_windows_test SYSTEM PRIVATE ${stb_SOURCE_DIR})
    target_link_libraries(ro_list_windows_test PRIVATE ro_core SDL3::SDL3)
    if(MSVC)
        target_compile_options(ro_list_windows_test PRIVATE /utf-8)
    endif()
    target_compile_features(ro_list_windows_test PRIVATE cxx_std_20)
    add_test(NAME ro_list_windows_test COMMAND ro_list_windows_test)
    # Cursor action table, hot spot, frame timing and the setType calls (cursor).
    add_executable(ro_game_cursor_test tests/game_cursor_test.cpp src/ui/game_cursor.cpp)
    target_link_libraries(ro_game_cursor_test PRIVATE ro_core SDL3::SDL3)
    if(MSVC)
        target_compile_options(ro_game_cursor_test PRIVATE /utf-8)
    endif()
    target_compile_features(ro_game_cursor_test PRIVATE cxx_std_20)
    add_test(NAME ro_game_cursor_test COMMAND ro_game_cursor_test)

    # control: JSON, event record waits, loopback server token / mode / limits (docs/2-dev/21-client/215-mcp-checklist.md).
    add_executable(ro_control_test tests/control_test.cpp src/control/control_json.cpp src/control/control_events.cpp src/control/control_server.cpp)
    if(WIN32)
        target_link_libraries(ro_control_test PRIVATE ws2_32)
    endif()
    if(MSVC)
        target_compile_options(ro_control_test PRIVATE /utf-8)
    endif()
    target_compile_features(ro_control_test PRIVATE cxx_std_20)
    add_test(NAME ro_control_test COMMAND ro_control_test)

    # --resource-log: walking the OpenGL names, bytes of a picture, this process's memory (gl_census.hpp, process_usage.hpp).
    add_executable(ro_resource_usage_test tests/resource_usage_test.cpp src/app/process_usage.cpp)
    if(WIN32)
        target_link_libraries(ro_resource_usage_test PRIVATE dxgi psapi)
    endif()
    if(MSVC)
        target_compile_options(ro_resource_usage_test PRIVATE /utf-8)
    endif()
    target_compile_features(ro_resource_usage_test PRIVATE cxx_std_20)
    add_test(NAME ro_resource_usage_test COMMAND ro_resource_usage_test)

    # control: Audio::play_result stages without a device (docs/2-dev/21-client/215-mcp-checklist.md MCP-06).
    add_executable(ro_audio_result_test tests/audio_result_test.cpp src/audio/audio.cpp)
    target_link_libraries(ro_audio_result_test PRIVATE SDL3::SDL3)
    if(MSVC)
        target_compile_options(ro_audio_result_test PRIVATE /utf-8)
    endif()
    target_compile_features(ro_audio_result_test PRIVATE cxx_std_20)
    add_test(NAME ro_audio_result_test COMMAND ro_audio_result_test)

    # refactor stage B: PacketDispatcher lookup and duplicate IDs.
    add_executable(ro_packet_dispatcher_test tests/packet_dispatcher_test.cpp src/net/packet_dispatcher.hpp)
    target_compile_features(ro_packet_dispatcher_test PRIVATE cxx_std_20)
    add_test(NAME ro_packet_dispatcher_test COMMAND ro_packet_dispatcher_test)
    # refactor stage B: every packet ID the old Online::handle() switch handled
    # still has a handler, no ID is registered twice, no unexpected length clash.
    add_test(NAME ro_packet_dispatch COMMAND ro_client --list-handlers --check
             ${CMAKE_CURRENT_SOURCE_DIR}/tests/packet_handlers_expected.txt)
    # Every built-in length (ro_core add_known_lengths and the modules'
    # add_lengths) agrees with the generated table the client loads.
    add_test(NAME ro_packet_lengths_builtin COMMAND ro_client --list-handlers --check
             ${CMAKE_CURRENT_SOURCE_DIR}/tests/packet_handlers_expected.txt
             --table ${PROJECT_SOURCE_DIR}/protocol/packet_lengths_20260219.txt)
    # refactor stage C: the module phase orders are the pre-stage-C call
    # orders, no module registers an ID Online's handler table takes, every
    # ID two modules share is listed, a module takes no ID it does not
    # register, and the ZC_CONFIG finding (refactor.md §11.6) still holds.
    add_test(NAME ro_module_order COMMAND ro_client --list-modules --check
             ${CMAKE_CURRENT_SOURCE_DIR}/tests/modules_expected.txt)
    # bugfix 2: ClientApp's windows take clicks top first (the reverse of
    # render_windows.cpp's drawing order, which the test reads).
    add_executable(ro_window_layers_test tests/window_layers_test.cpp src/ui/window_layers.cpp)
    target_compile_features(ro_window_layers_test PRIVATE cxx_std_20)
    add_test(NAME ro_window_layers_test COMMAND ro_window_layers_test
             ${CMAKE_CURRENT_SOURCE_DIR}/src/render/render_windows.cpp)
    # ui-finish: the window stack (raise, hit order, recorded drawing), the
    # tags in render_windows.cpp, and the lock-on arrow's frames.
    add_executable(ro_ui_finish_test tests/ui_finish_test.cpp src/ui/window_stack.cpp src/ui/window_layers.cpp src/app/lock_on.cpp)
    target_link_libraries(ro_ui_finish_test PRIVATE ro_core SDL3::SDL3)
    if(MSVC)
        target_compile_options(ro_ui_finish_test PRIVATE /utf-8)
    endif()
    target_compile_features(ro_ui_finish_test PRIVATE cxx_std_20)
    add_test(NAME ro_ui_finish_test COMMAND ro_ui_finish_test ${CMAKE_CURRENT_SOURCE_DIR}/src/render/render_windows.cpp)
    # Review fixes (session): the login worker's PIN channel after the window
    # closed, and the command-line checks (--pitch, --distance, --shop-test, --web-server).
    add_executable(ro_session_test tests/session_test.cpp src/app/client_options.cpp src/app/hd_pack.cpp src/ui/ui_scale.cpp src/ui/ui.cpp
                   src/render/text.cpp src/app/preferences.cpp src/app/key_bindings.cpp)
    target_include_directories(ro_session_test SYSTEM PRIVATE ${stb_SOURCE_DIR})
    target_link_libraries(ro_session_test PRIVATE ro_core SDL3::SDL3)
    if(MSVC)
        target_compile_options(ro_session_test PRIVATE /utf-8)
    endif()
    target_compile_features(ro_session_test PRIVATE cxx_std_20)
    add_test(NAME ro_session_test COMMAND ro_session_test)
    # agent: what a plugin's actions are refused for and how they are settled, over a game of plain values.
    add_executable(ro_action_runner_test tests/action_runner_test.cpp src/game_api/action_runner.cpp src/game_api/action_plans.cpp
                   src/game_api/action_args.cpp src/game_api/item_rules.cpp src/game_api/item_fingerprint.cpp
                   src/control/control_json.cpp)
    target_include_directories(ro_action_runner_test PRIVATE src)
    target_link_libraries(ro_action_runner_test PRIVATE ro_core)
    if(MSVC)
        target_compile_options(ro_action_runner_test PRIVATE /utf-8)
    endif()
    target_compile_features(ro_action_runner_test PRIVATE cxx_std_20)
    add_test(NAME ro_action_runner_test COMMAND ro_action_runner_test)
    # agent: a plugin's steps on the login screens: arguments, stages, what is never tried twice.
    add_executable(ro_login_steps_test tests/login_steps_test.cpp src/login/login_steps.cpp src/game_api/login_view.cpp
                   src/control/control_json.cpp)
    target_include_directories(ro_login_steps_test PRIVATE src)
    target_link_libraries(ro_login_steps_test PRIVATE ro_core)
    if(MSVC)
        target_compile_options(ro_login_steps_test PRIVATE /utf-8)
    endif()
    target_compile_features(ro_login_steps_test PRIVATE cxx_std_20)
    add_test(NAME ro_login_steps_test COMMAND ro_login_steps_test)
    # agent: which of the player's own clicks and keys take the character over from a plugin.
    add_executable(ro_player_input_test tests/player_input_test.cpp src/app/player_input.cpp)
    target_include_directories(ro_player_input_test PRIVATE src)
    target_link_libraries(ro_player_input_test PRIVATE ro_core)
    if(MSVC)
        target_compile_options(ro_player_input_test PRIVATE /utf-8)
    endif()
    target_compile_features(ro_player_input_test PRIVATE cxx_std_20)
    add_test(NAME ro_player_input_test COMMAND ro_player_input_test)
    # agent: logging in again after a lost connection, against a made-up login server on this machine.
    add_executable(ro_reconnect_test tests/reconnect_test.cpp src/app/reconnect.cpp src/locale/network_text.cpp)
    target_include_directories(ro_reconnect_test PRIVATE src)
    target_link_libraries(ro_reconnect_test PRIVATE ro_core)
    if(WIN32)
        target_link_libraries(ro_reconnect_test PRIVATE ws2_32)
    endif()
    if(MSVC)
        target_compile_options(ro_reconnect_test PRIVATE /utf-8)
    endif()
    target_compile_features(ro_reconnect_test PRIVATE cxx_std_20)
    add_test(NAME ro_reconnect_test COMMAND ro_reconnect_test)
    # skill-sweep: the plan TSV, the resume file, the State setups and the combo steps.
    # batch 5: active guild skills from the guild window and the hotkey bar.
    add_executable(ro_guild_skill_test tests/guild_skill_test.cpp)
    target_link_libraries(ro_guild_skill_test PRIVATE ro_core)
    target_include_directories(ro_guild_skill_test PRIVATE src)
    if(MSVC)
        target_compile_options(ro_guild_skill_test PRIVATE /utf-8)
    endif()
    target_compile_features(ro_guild_skill_test PRIVATE cxx_std_20)
    add_test(NAME ro_guild_skill_test COMMAND ro_guild_skill_test)
    add_executable(ro_skill_sweep_test tests/skill_sweep_test.cpp src/sweep/skill_sweep_plan.cpp src/sweep/skill_sweep_combo.cpp)
    target_compile_features(ro_skill_sweep_test PRIVATE cxx_std_20)
    target_link_libraries(ro_skill_sweep_test PRIVATE ro_core)
    add_test(NAME ro_skill_sweep_test COMMAND ro_skill_sweep_test)
    # mounts: the body a class mount, an outfit or the all-jobs mount puts a player in.
    add_executable(ro_mount_body_test tests/mount_body_test.cpp src/world/mount_body.cpp)
    target_compile_features(ro_mount_body_test PRIVATE cxx_std_20)
    add_test(NAME ro_mount_body_test COMMAND ro_mount_body_test)
    # cooldown-fan: skill and item cooldown bookkeeping.
    add_executable(ro_cooldowns_test tests/cooldowns_test.cpp src/skills/cooldowns.cpp)
    target_compile_features(ro_cooldowns_test PRIVATE cxx_std_20)
    add_test(NAME ro_cooldowns_test COMMAND ro_cooldowns_test)
    # element icons over monsters: the table and the pictures.
    add_executable(ro_mob_elements_test tests/mob_elements_test.cpp src/world/mob_elements.cpp)
    target_compile_features(ro_mob_elements_test PRIVATE cxx_std_20)
    target_link_libraries(ro_mob_elements_test PRIVATE ro_core)
    add_test(NAME ro_mob_elements_test COMMAND ro_mob_elements_test ${CMAKE_BINARY_DIR}/mob_element_db.tsv)
    # window-chrome: close box place and the neon outline.
    # npc-markup: <b>, <i>, <font>, link tags in NPC lines; the whole twRO table when built.
    add_executable(ro_npc_markup_test tests/npc_markup_test.cpp src/ui/npc_markup.cpp)
    target_compile_features(ro_npc_markup_test PRIVATE cxx_std_20)
    target_link_libraries(ro_npc_markup_test PRIVATE ro_core)
    add_test(NAME ro_npc_markup_test COMMAND ro_npc_markup_test ${CMAKE_BINARY_DIR}/twro_text.tsv)
    # R7 dialog fix: Esc at each server step, close / clear without a window.
    add_executable(ro_npc_dialog_rules_test tests/npc_dialog_rules_test.cpp)
    target_compile_features(ro_npc_dialog_rules_test PRIVATE cxx_std_20)
    target_include_directories(ro_npc_dialog_rules_test PRIVATE src)
    target_link_libraries(ro_npc_dialog_rules_test PRIVATE ro_core)
    add_test(NAME ro_npc_dialog_rules_test COMMAND ro_npc_dialog_rules_test)
    add_executable(ro_window_chrome_test tests/window_chrome_test.cpp src/ui/window_chrome.cpp)
    target_compile_features(ro_window_chrome_test PRIVATE cxx_std_20)
    add_test(NAME ro_window_chrome_test COMMAND ro_window_chrome_test)
    # Sight / Ruwach: effects while an option bit is on.
    add_executable(ro_option_effects_test tests/option_effects_test.cpp)
    target_compile_features(ro_option_effects_test PRIVATE cxx_std_20)
    add_test(NAME ro_option_effects_test COMMAND ro_option_effects_test)
    # skill-targets: where an STR effect's art sits on a unit or a cell.
    add_executable(ro_str_layout_test tests/str_layout_test.cpp)
    target_compile_features(ro_str_layout_test PRIVATE cxx_std_20)
    add_test(NAME ro_str_layout_test COMMAND ro_str_layout_test)
    # ambient-uv: RSW ambient sounds (range, volume, cycle, map change).
    add_executable(ro_ambient_sound_test tests/ambient_sound_test.cpp src/audio/ambient_sound.cpp)
    target_link_libraries(ro_ambient_sound_test PRIVATE ro_core)
    target_compile_features(ro_ambient_sound_test PRIVATE cxx_std_20)
    if(MSVC)
        target_compile_options(ro_ambient_sound_test PRIVATE /utf-8)
    endif()
    add_test(NAME ro_ambient_sound_test COMMAND ro_ambient_sound_test)
    # HD texture packs: mount order, pack discovery, the layer switch.
    add_executable(ro_hd_pack_test tests/hd_pack_test.cpp src/app/hd_pack.cpp)
    target_link_libraries(ro_hd_pack_test PRIVATE ro_core)
    target_compile_features(ro_hd_pack_test PRIVATE cxx_std_20)
    if(MSVC)
        target_compile_options(ro_hd_pack_test PRIVATE /utf-8)
    endif()
    add_test(NAME ro_hd_pack_test COMMAND ro_hd_pack_test)
    # hd-render: supersampling sizes, filters, rebuild rules (supersample_plan.hpp).
    add_executable(ro_supersample_test tests/supersample_test.cpp)
    target_compile_features(ro_supersample_test PRIVATE cxx_std_20)
    if(MSVC)
        target_compile_options(ro_supersample_test PRIVATE /utf-8)
    endif()
    add_test(NAME ro_supersample_test COMMAND ro_supersample_test)
    # plugins: manifests with hostile paths, a real child process, private files, saved permissions, marks.
    add_executable(ro_plugin_child tests/plugin_child.cpp)
    if(WIN32)
        target_link_libraries(ro_plugin_child PRIVATE ws2_32)
    endif()
    target_compile_features(ro_plugin_child PRIVATE cxx_std_20)
    add_executable(ro_plugin_shell_test tests/plugin_shell_test.cpp ${RO_PLUGIN_SHELL} src/control/control_json.cpp)
    target_compile_features(ro_plugin_shell_test PRIVATE cxx_std_20)
    target_link_libraries(ro_plugin_shell_test PRIVATE ro_core)
    if(MSVC)
        target_compile_options(ro_plugin_shell_test PRIVATE /utf-8)
        target_compile_options(ro_plugin_child PRIVATE /utf-8)
    endif()
    add_dependencies(ro_plugin_shell_test ro_plugin_child)
    add_test(NAME ro_plugin_shell_test COMMAND ro_plugin_shell_test $<TARGET_FILE:ro_plugin_child>)
    # plugins: the plugin window, the consent box, the keys and make_plugin_host() around a fake core.
    add_executable(ro_plugin_ui_test tests/plugin_ui_test.cpp ${RO_PLUGIN_SHELL} src/plugins/make_plugin_host.cpp src/plugins/plugin_keys.cpp
                   src/windows/plugin_ui_window.cpp src/login/plugin_consent_box.cpp src/login/login_ui.cpp src/world/weapon_look.cpp src/skills/skill_hit_effects.cpp
                   src/world/doll_look.cpp src/control/control_json.cpp src/app/client_options.cpp src/app/hd_pack.cpp src/app/preferences.cpp
                   src/app/key_bindings.cpp src/ui/ui_panel.cpp src/ui/ui.cpp src/ui/ui_scale.cpp src/ui/minimap_column.cpp src/render/text.cpp
                   src/windows/command_table.cpp)
    target_include_directories(ro_plugin_ui_test SYSTEM PRIVATE ${stb_SOURCE_DIR})
    target_link_libraries(ro_plugin_ui_test PRIVATE ro_core SDL3::SDL3)
    target_compile_features(ro_plugin_ui_test PRIVATE cxx_std_20)
    if(MSVC)
        target_compile_options(ro_plugin_ui_test PRIVATE /utf-8)
    endif()
    add_test(NAME ro_plugin_ui_test COMMAND ro_plugin_ui_test)
    # plugins: make_plugin_host() with the real host, launcher, files and a child process.
    add_executable(ro_plugin_whole_test tests/plugin_whole_test.cpp ${RO_PLUGIN_SHELL} src/plugins/make_plugin_host.cpp
                   src/control/control_json.cpp src/app/client_options.cpp src/app/hd_pack.cpp src/app/preferences.cpp src/app/key_bindings.cpp
                   src/ui/ui_scale.cpp src/windows/command_table.cpp)
    target_link_libraries(ro_plugin_whole_test PRIVATE ro_core ro_plugin_host SDL3::SDL3)
    if(MSVC)
        target_compile_options(ro_plugin_whole_test PRIVATE /utf-8)
    endif()
    add_dependencies(ro_plugin_whole_test ro_plugin_child)
    add_test(NAME ro_plugin_whole_test COMMAND ro_plugin_whole_test $<TARGET_FILE:ro_plugin_child>)
    # agent (docs/2-dev/26-agent): what a plugin host reads: items, events, names and queries.
    set(agent_json src/control/control_json.cpp)
    add_executable(ro_game_api_items_test tests/game_api_items_test.cpp src/game_api/item_fingerprint.cpp src/game_api/item_records.cpp
                   src/game_api/game_facts.cpp src/game_api/agent_catalog.cpp src/game_api/login_view.cpp ${agent_json})
    add_executable(ro_game_api_events_test tests/game_api_events_test.cpp src/game_api/attack_evidence.cpp
                   src/game_api/change_tracker.cpp src/game_api/feed_writer.cpp ${agent_json})
    add_executable(ro_game_api_query_test tests/game_api_query_test.cpp src/game_api/grid_query.cpp src/game_api/query_params.cpp
                   src/game_api/agent_catalog.cpp ${agent_json})
    foreach(name ro_game_api_items_test ro_game_api_events_test ro_game_api_query_test)
        target_link_libraries(${name} PRIVATE ro_core)
        target_compile_features(${name} PRIVATE cxx_std_20)
        if(MSVC)
            target_compile_options(${name} PRIVATE /utf-8)
        endif()
    endforeach()
    add_test(NAME ro_game_api_items_test COMMAND ro_game_api_items_test)
    add_test(NAME ro_game_api_events_test COMMAND ro_game_api_events_test)
    add_test(NAME ro_game_api_query_test COMMAND ro_game_api_query_test ${CMAKE_BINARY_DIR}/agent_catalog.tsv)
    # The same from real packets: ro_client's own objects without its main().
    add_executable(ro_snapshot_reader_test tests/snapshot_reader_test.cpp
                   "$<FILTER:$<TARGET_OBJECTS:ro_client>,EXCLUDE,[/\\\\]main\\.(cpp\\.)?(obj|o)$>")
    target_link_libraries(ro_snapshot_reader_test PRIVATE ro_core SDL3::SDL3 OpenGL::GL ZLIB::ZLIB ro_city ro_plugin_host)
    target_compile_features(ro_snapshot_reader_test PRIVATE cxx_std_20)
    if(WIN32)
        target_link_libraries(ro_snapshot_reader_test PRIVATE ws2_32 dwmapi dxgi psapi)
    endif()
    if(MSVC)
        target_compile_options(ro_snapshot_reader_test PRIVATE /utf-8)
    endif()
    add_test(NAME ro_snapshot_reader_test COMMAND ro_snapshot_reader_test)
    # agent: ClientApp behind the plugin host: the packets of its actions, and whose input ends them.
    add_executable(ro_client_game_api_test tests/client_game_api_test.cpp
                   "$<FILTER:$<TARGET_OBJECTS:ro_client>,EXCLUDE,[/\\\\]main\\.(cpp\\.)?(obj|o)$>")
    target_link_libraries(ro_client_game_api_test PRIVATE ro_core SDL3::SDL3 OpenGL::GL ZLIB::ZLIB ro_city ro_plugin_host)
    target_compile_features(ro_client_game_api_test PRIVATE cxx_std_20)
    if(WIN32)
        target_link_libraries(ro_client_game_api_test PRIVATE ws2_32 dwmapi dxgi psapi)
    endif()
    if(MSVC)
        target_compile_options(ro_client_game_api_test PRIVATE /utf-8)
    endif()
    add_test(NAME ro_client_game_api_test COMMAND ro_client_game_api_test)
    # plugin host: protocol, epochs, tickets, lease, limits; ro_plugin_test_host is the same host over a small
    # made-up game for the Python side's tests (not installed).
    foreach(plugin_target ro_plugin_logic_test ro_plugin_host_test ro_plugin_ipc_test ro_plugin_test_host)
        string(REGEX REPLACE "^ro_" "" plugin_source ${plugin_target})
        add_executable(${plugin_target} tests/${plugin_source}.cpp tests/plugin_fakes.hpp src/control/control_json.cpp)
        target_link_libraries(${plugin_target} PRIVATE ro_plugin_host)
        if(MSVC)
            target_compile_options(${plugin_target} PRIVATE /utf-8)
        endif()
        if(NOT plugin_target STREQUAL ro_plugin_test_host)
            add_test(NAME ${plugin_target} COMMAND ${plugin_target})
        endif()
    endforeach()
endif()
