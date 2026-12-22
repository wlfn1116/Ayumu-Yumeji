namespace Ayumu_Yumeji.Lcf;

public static partial class LcfSchema
{
    private const string Data = """
#Actor
1|name|T|||||||Name
2|title|T|||||||Nickname
=Graphic
3|character_name|T|CharSet||||||Graphic
4|character_index|I||0|||||+Graphic, position
5|transparent|B||0|||||Transparent
15|face_name|T|FaceSet||||||Faceset
16|face_index|I||0|||||+Faceset, position
=Levels
7|initial_level|I||1|||||Initial level
8|final_level|I||50|99||||Max level
41|exp_base|I||30|300||||Experience curve
42|exp_inflation|I||30|300||||+Experience curve, extra value
43|exp_correction|I||0|||||+Experience curve, acceleration
=Battle
9|critical_hit|B||1|||||Critical rate
10|critical_hit_chance|I||30|||||+Critical rate, one in
21|two_weapon|B||0|||||Dual wield
22|lock_equipment|B||0|||||Fixed equipment
23|auto_battle|B||0|||||Auto battle~Autobattle
24|super_guard|B||0|||||Mighty guard
56|unarmed_animation|R|Animation|1|||||Barehand animation
57|class_id|R|Class|0|||1||Class
59|battle_x|I||220|||1||Battle position
60|battle_y|I||120|||1||+Battle position, Y
62|battler_animation|R|BattlerAnimation|1|||1||Battler animation
80|battle_commands|V|Int32||||1|BattleCommand|Battle commands
66|rename_skill|B||0|||||Skills: Command name
67|skill_name|T|||||||+Skills: Command name, text
=Statistics by level
31|parameters|P|||||||Parameter curves
=Starting equipment
51|initial_equipment|Q|||||||Starting equipment
=Skills learned
63|skills|A|Learning||||||Skills
=Resistance to states
72|state_ranks|V|UInt8|||71||State|State rate
=Resistance to elements
74|attribute_ranks|V|UInt8|||73||Attribute|Element rate~Element guard
=EasyRPG Player
201|easyrpg_actorai|E|Actor_AutoBattle|-1|||||Auto battle behavior
202|easyrpg_prevent_critical|B||0|||||Prevent critical hits
203|easyrpg_raise_evasion|B||0|||||Physical evasion up
204|easyrpg_immune_to_attribute_downshifts|B||0|||||Immune to element down
205|easyrpg_ignore_evasion|B||0|||||Barehand ignores evasion
206|easyrpg_unarmed_hit|I||-1|||||Barehand accuracy
208|easyrpg_unarmed_state_set|M||||207||State|Barehand states
209|easyrpg_unarmed_state_chance|I||0|||||Barehand state chance
211|easyrpg_unarmed_attribute_set|M||||210||Attribute|Barehand elements
212|easyrpg_dual_attack|B||0|||||Barehand double attack
213|easyrpg_attack_all|B||0|||||Barehand hits all enemies
#Class
1|name|T|||||||Name
21|two_weapon|B||0|||||Dual wield
22|lock_equipment|B||0|||||Fixed equipment
23|auto_battle|B||0|||||Autobattle
24|super_guard|B||0|||||Mighty guard
41|exp_base|I||300|||||Experience curve
42|exp_inflation|I||300|||||+Experience curve, extra value
43|exp_correction|I||0|||||+Experience curve, acceleration
62|battler_animation|R|BattlerAnimation|0|||||Battler animation
80|battle_commands|V|Int32|||||BattleCommand|Battle commands
=Statistics by level
31|parameters|P|||||||Parameter curves
=Skills learned
63|skills|A|Learning||||||Skills
=Resistance to states
72|state_ranks|V|UInt8|||71||State|State rate
=Resistance to elements
74|attribute_ranks|V|UInt8|||73||Attribute|Element rate
#Learning
1|level|I||1|||||Level
2|skill_id|R|Skill|1|||||Skill
#Skill
1|name|T|||||||Name
2|description|T|||||||Description
8|type|E|Skill_Type|0|||||Skill type
12|scope|E|Skill_Scope|0|||||Scope
9|sp_type|E|Skill_SpType|0|||1||MP cost
11|sp_cost|I||0|||||+MP cost, points
10|sp_percent|I||0|||1||+MP cost, percent
18|occasion_field|B||1|||||Occasion: Field
19|occasion_battle|B||0|||||Occasion: Battle
=Messages
3|using_message1|T|||||||Usage message
4|using_message2|T|||||||+Usage message, line 2
7|failure_message|E|Skill_FailureMessage|0|||||Skill fail message
=Effect
14|animation_id|R|Animation|1|||||Animation
16|sound_effect|S|Sound||||||Sound effect
13|switch_id|R|Switch|1|||||Switch toggle ON/OFF
21|physical_rate|I||0|||||Physical rate
22|magical_rate|I||3|||||Magical rate
23|variance|I||4|||||Variance
24|power|I||0|||||Base value
25|hit|I||100|||||Success rate
31|affect_hp|B||0|||||Reduce parameter: HP
32|affect_sp|B||0|||||Reduce parameter: MP
33|affect_attack|B||0|||||Reduce parameter: Attack
34|affect_defense|B||0|||||Reduce parameter: Defense
35|affect_spirit|B||0|||||Reduce parameter: Mind
36|affect_agility|B||0|||||Reduce parameter: Agility
37|absorb_damage|B||0|||||Absorb
38|ignore_defense|B||0|||||Ignore defense
45|affect_attr_defence|B||0|||||Reduce resistance
20|reverse_state_effect|B|States_Effect|0|||1||States: Inflict or remove
=States inflicted
42|state_effects|M||||41||State|Inflict state~States
=Elements
44|attribute_effects|M||||43||Attribute|Attack element
=Battler animation
49|battler_animation|R|Actor|-1|||1||Battler animation, actor
50|battler_animation_data|A|BattlerAnimationItemSkill||||1|Actor|Battler animation
=EasyRPG Player
201|easyrpg_battle2k3_message|T|||||1||Message in battle
202|easyrpg_ignore_reflect|B||0|||1||Ignores reflect
203|easyrpg_state_hit|I||-1|||||State accuracy
204|easyrpg_attribute_hit|I||-1|||||Element accuracy
205|easyrpg_ignore_restrict_skill|B||0|||||Ignores the physical restriction
206|easyrpg_ignore_restrict_magic|B||0|||||Ignores the magical restriction
207|easyrpg_enable_stat_absorbing|B||0|||||Absorbs statistics
208|easyrpg_affected_by_evade_all_physical_attacks|B||0|||1||Affected by evade all attacks
209|easyrpg_critical_hit_chance|I||0|||||Critical rate
210|easyrpg_affected_by_row_modifiers|B||0|||1||Affected by row
211|easyrpg_hp_type|E|Skill_SpType|0|||1||HP cost
212|easyrpg_hp_percent|I||0|||1||+HP cost, percent
213|easyrpg_hp_cost|I||0|||||+HP cost, points
#Item
1|name|T|||||||Name
2|description|T|||||||Description
3|type|E|Item_Type|0|||||Type
5|price|I||0|||||Cost
6|uses|I||1|||||Consumption limit
=Weapon, armor, and accessory
11|atk_points1|I||0|||||Attack
12|def_points1|I||0|||||Defense
13|spi_points1|I||0|||||Mind
14|agi_points1|I||0|||||Agility
15|two_handed|B|Item_Hands|0|||||Wield type
16|sp_cost|I||0|||||MP cost
17|hit|I||90|||||Accuracy
18|critical_hit|I||0|||||Critical rate
20|animation_id|R|Animation|1|||||Animation
21|preemptive|B||0|||||Start with initiative~Pre-emptive advantage during battle
22|dual_attack|B||0|||||Double attack~Attack twice at the same time
23|attack_all|B||0|||||Attack all enemies~Attack all enemies at the same time
24|ignore_evasion|B||0|||||Ignore evasion~Ignore enemy dodge rate
25|prevent_critical|B||0|||||Prevent critical hits
26|raise_evasion|B||0|||||Physical evasion up~Increase dodge rate for physical attacks
27|half_sp_cost|B||0|||||Half MP cost
28|no_terrain_damage|B||0|||||Negate terrain damage
29|cursed|B||0|||1||Player can't unequip
69|weapon_animation|R|Actor|-1|||1||Battler animation, actor
70|animation_data|A|BattlerAnimationItemSkill||||1|Actor|Battler animation
75|ranged_trajectory|E|Item_Trajectory|0|||||Trajectory
76|ranged_target|E|Item_Target|0|||||Target
=Medicine
31|entire_party|B|Item_Scope|0|||||Scope
32|recover_hp_rate|I||0|||||HP recovery
33|recover_hp|I||0|||||+HP recovery, points
34|recover_sp_rate|I||0|||||MP recovery
35|recover_sp|I||0|||||+MP recovery, points
37|occasion_field1|B||0|||||Only usable in menu
38|ko_only|B||0|||||Only effective on dead actors
=Seed
41|max_hp_points|I||0|||||Maximum HP
42|max_sp_points|I||0|||||Maximum MP
43|atk_points2|I||0|||||Attack (seed)
44|def_points2|I||0|||||Defense (seed)
45|spi_points2|I||0|||||Mind (seed)
46|agi_points2|I||0|||||Agility (seed)
=Book, special item, and switch
51|using_message|E|Item_Message|0|||||Battlelog message~Usage message
53|skill_id|R|Skill|1|||||Skill
71|use_skill|B||0|||1||+Skill, use
55|switch_id|R|Switch|1|||||Switch toggle ON/OFF
57|occasion_field2|B||1|||||Occasion: Field
58|occasion_battle|B||0|||||Occasion: Battle
=Who can use it
62|actor_set|M||||61||Actor|Actors
73|class_set|M||||72|1|Class|Classes
=States
64|state_set|M||||63||State|States
67|state_chance|I||0|||||State rate
68|reverse_state_effect|B|States_Effect|0|||||States: Inflict or remove
=Elements
66|attribute_set|M||||65||Attribute|Attack element
=EasyRPG Player
201|easyrpg_using_message|T|||||||Message in battle
202|easyrpg_max_count|I||-1|||||Most carried
#Enemy
1|name|T|||||||Name
2|battler_name|T|Monster||||||Graphic
3|battler_hue|I||0|||||+Graphic, hue
10|transparent|B||0|||||Transparent
28|levitate|B||0|||||Flying
=Statistics
4|max_hp|I||10|||||Maximum HP
5|max_sp|I||10|||||Maximum MP
6|attack|I||10|||||Attack
7|defense|I||10|||||Defense
8|spirit|I||10|||||Mind
9|agility|I||10|||||Agility
21|critical_hit|B||0|||||Critical %
22|critical_hit_chance|I||30|||||+Critical %, one in
26|miss|B||0|||||Normal attacks miss
=Reward
11|exp|I||0|||||Experience
12|gold|I||0|||||Money
13|drop_id|R|Item|0|||||Items~Item
14|drop_prob|I||100|||||Item drop rate
=Actions
42|actions|A|EnemyAction||||||Attack patterns
=Resistance to states
32|state_ranks|V|UInt8|||31||State|State rate
=Resistance to elements
34|attribute_ranks|V|UInt8|||33||Attribute|Element rate
=EasyRPG Player
201|easyrpg_enemyai|E|Enemy_Behavior|-1|||||Behavior
202|easyrpg_prevent_critical|B||0|||||Prevent critical hits
203|easyrpg_raise_evasion|B||0|||||Physical evasion up
204|easyrpg_immune_to_attribute_downshifts|B||0|||||Immune to element down
205|easyrpg_ignore_evasion|B||0|||||Attacks ignore evasion
206|easyrpg_hit|I||-1|||||Attack accuracy
208|easyrpg_state_set|M||||207||State|Attack states
209|easyrpg_state_chance|I||0|||||Attack state chance
211|easyrpg_attribute_set|M||||210||Attribute|Attack elements
212|easyrpg_super_guard|B||0|||||Mighty guard
213|easyrpg_attack_all|B||0|||||Attacks the whole party
=Maniac Patch
15|maniac_unarmed_animation|R|Animation|1|||||Attack animation
#EnemyAction
1|kind|E|EnemyAction_Kind|0|||||Behaviour
2|basic|E|EnemyAction_Basic|1|||||Basic action
3|skill_id|R|Skill|1|||||Skill
4|enemy_id|R|Enemy|1|||||Transform
13|rating|I||50|||||Rating
=When
5|condition_type|E|EnemyAction_ConditionType|0|||||Condition
6|condition_param1|I||0|||||Condition, from
7|condition_param2|I||0|||||Condition, to
8|switch_id|R|Switch|1|||||Switch
=After it
9|switch_on|B||0|||||Switch ON after action
10|switch_on_id|R|Switch|1|||||+Switch ON after action, switch
11|switch_off|B||0|||||Switch OFF after action
12|switch_off_id|R|Switch|1|||||+Switch OFF after action, switch
#Troop
1|name|T|||||||Name
3|auto_alignment|B|Troop_Configuration|0|||1||Configuration
6|appear_randomly|B||0|||1||Appear randomly
=Members
2|members|A|TroopMember||||||Enemies
=Terrain it appears on
5|terrain_set|M||||4||Terrain|Terrain
=Battle events
11|pages|A|TroopPage||||||Battle events
#TroopMember
1|enemy_id|R|Enemy|1|||||Enemy
2|x|I||0|||||X
3|y|I||0|||||Y
4|invisible|B||0|||||Appear midway
#TroopPage
=Runs when
2|condition|S|TroopPageCondition||||||Conditions
=Commands
12|event_commands|C||||11|||Event commands
#TroopPageCondition
1|flags|F|TroopPageCondition_Flags||||||Conditions
2|switch_a_id|R|Switch|1|||||Switch
3|switch_b_id|R|Switch|1|||||Switch 2
4|variable_id|R|Variable|1|||||Variable
5|variable_value|I||0|||||Variable, or above
6|turn_a|I||0|||||Turn No., every
7|turn_b|I||0|||||Turn No., from
8|fatigue_min|I||0|||||Party HP, least
9|fatigue_max|I||100|||||Party HP, most
10|enemy_id|I||0|||||Enemy
11|enemy_hp_min|I||0|||||Enemy HP, least
12|enemy_hp_max|I||100|||||Enemy HP, most
13|actor_id|R|Actor|1|||||Actor
14|actor_hp_min|I||0|||||Actor HP, least
15|actor_hp_max|I||100|||||Actor HP, most
16|turn_enemy_id|I||0|||1||Enemy with turn count
17|turn_enemy_a|I||0|||1||Enemy turn count, every
18|turn_enemy_b|I||0|||1||Enemy turn count, from
19|turn_actor_id|R|Actor|1|||1||Actor with turn count
20|turn_actor_a|I||0|||1||Actor turn count, every
21|turn_actor_b|I||0|||1||Actor turn count, from
22|command_actor_id|R|Actor|1|||1||Battle command, actor
23|command_id|R|BattleCommand|1|||1||Battle command
#Attribute
1|name|T|||||||Name
2|type|E|Attribute_Type|0|||||Attribute type
=Damage by rank, percent
11|a_rate|I||300|||||Damage multiplier A
12|b_rate|I||200|||||Damage multiplier B
13|c_rate|I||100|||||Damage multiplier C
14|d_rate|I||50|||||Damage multiplier D
15|e_rate|I||0|||||Damage multiplier E
#State
1|name|T|||||||Name
2|type|E|State_Persistence|0|||||Removal conditions
3|color|I||6|||||Color
4|priority|I||50|||||Rating
5|restriction|E|State_Restriction|0|||||Restrictions
=Chance by rank, percent
11|a_rate|I||100|||||State rate A
12|b_rate|I||80|||||State rate B
13|c_rate|I||60|||||State rate C
14|d_rate|I||30|||||State rate D
15|e_rate|I||0|||||State rate E
=Recovery
21|hold_turn|I||0|||||Recover naturally
22|auto_release_prob|I||0|||||+Recover naturally, chance
23|release_by_damage|I||0|||||Recover when hit
=Effect
30|affect_type|E|State_AffectType|0|||1||Actor status
31|affect_attack|B||0|||||Reduce stats by half: Attack~Actor status: Attack
32|affect_defense|B||0|||||Reduce stats by half: Defense~Actor status: Defense
33|affect_spirit|B||0|||||Reduce stats by half: Mind~Actor status: Mind
34|affect_agility|B||0|||||Reduce stats by half: Agility~Actor status: Agility
35|reduce_hit_ratio|I||100|||||Accuracy modifier
36|avoid_attacks|B||0|||1||100% dodge
37|reflect_magic|B||0|||1||Reflect magic
38|cursed|B||0|||1||Fixed equipment
39|battler_animation_id|R|Animation|100|||1||Animation
41|restrict_skill|B||0|||||Unable to use skill: Physical rate
42|restrict_skill_level|I||0|||||+Unable to use skill: Physical rate, at least
43|restrict_magic|B||0|||||Unable to use skill: Magical rate
44|restrict_magic_level|I||0|||||+Unable to use skill: Magical rate, at least
=HP and MP over time
45|hp_change_type|E|State_ChangeType|0|||||HP
61|hp_change_max|I||0|||||HP: Every turn in battle
62|hp_change_val|I||0|||||+HP: Every turn in battle, points
63|hp_change_map_steps|I||0|||||HP: On field map
64|hp_change_map_val|I||0|||||+HP: On field map, points
46|sp_change_type|E|State_ChangeType|0|||||MP
65|sp_change_max|I||0|||||MP: Every turn in battle
66|sp_change_val|I||0|||||+MP: Every turn in battle, points
67|sp_change_map_steps|I||0|||||MP: On field map
68|sp_change_map_val|I||0|||||+MP: On field map, points
=Messages
51|message_actor|T|||||||State afflicted on actor
52|message_enemy|T|||||||State afflicted on enemy
53|message_already|T|||||||Already inflicted
54|message_affected|T|||||||State still active
55|message_recovery|T|||||||State removed
=EasyRPG Player
201|easyrpg_immune_states|M||||200||State|Removes states
#Animation
1|name|T|||||||Name
2|animation_name|T|Battle||||||Animation graphic
3|large|B||0|||||+Animation graphic, large cells
9|scope|E|Animation_Scope|0|||||Scope
10|position|E|Animation_Position|2|||||Y-position
=Sound and flash
6|timings|A|AnimationTiming||||||SE and flash timing
=Frames
12|frames|A|AnimationFrame||||||Frames
#AnimationTiming
1|frame|I||0|||||Frame #
2|se|S|Sound||||||Sound effect
3|flash_scope|E|AnimationTiming_FlashScope|0|||||Flash range
4|flash_red|I||31|||||Red
5|flash_green|I||31|||||Green
6|flash_blue|I||31|||||Blue
7|flash_power|I||31|||||Strength
8|screen_shake|E|AnimationTiming_ScreenShake|0|||||Shake
#AnimationFrame
1|cells|A|AnimationCellData||||||Cells
#AnimationCellData
1|valid|B||1|||||Shown
2|cell_id|I||0|||||Cell
3|x|I||0|||||X
4|y|I||0|||||Y
5|zoom|I||100|||||Size %
6|tone_red|I||100|||||Red %
7|tone_green|I||100|||||Green %
8|tone_blue|I||100|||||Blue %
9|tone_gray|I||100|||||Saturation %
10|transparency|I||0|||||Transparency %
#Terrain
1|name|T|||||||Name
2|damage|I||0|||||Damage
3|encounter_rate|I||100|||||Encounter rate
4|background_name|T|Backdrop||||||Battle background graphic
5|boat_pass|B||0|||||Boat can pass
6|ship_pass|B||0|||||Ship can pass
7|airship_pass|B||1|||||Airship can pass
9|airship_land|B||1|||||Airship can land
11|bush_depth|E|Terrain_BushDepth|0|||||Character display
15|footstep|S|Sound||||1||Footsteps
16|on_damage_se|B||0|||1||Footsteps: Only when damage is taken
=Battle background, RPG Maker 2003
17|background_type|E|Terrain_BGAssociation|0|||1||Battle background: Kind
21|background_a_name|T|Frame||||1||Background (back)
22|background_a_scrollh|B||0|||1||Background (back): Loop horizontally
24|background_a_scrollh_speed|I||0|||1||+Background (back): Loop horizontally, speed
23|background_a_scrollv|B||0|||1||Background (back): Loop vertically
25|background_a_scrollv_speed|I||0|||1||+Background (back): Loop vertically, speed
30|background_b|B||0|||1||Background (front)
31|background_b_name|T|Frame||||1||+Background (front), graphic
32|background_b_scrollh|B||0|||1||Background (front): Loop horizontally
34|background_b_scrollh_speed|I||0|||1||+Background (front): Loop horizontally, speed
33|background_b_scrollv|B||0|||1||Background (front): Loop vertically
35|background_b_scrollv_speed|I||0|||1||+Background (front): Loop vertically, speed
=Special battles, RPG Maker 2003
40|special_flags|F|Terrain_Flags||||1||Battle formation rate
41|special_back_party|I||15|||1||Preemptive attack
42|special_back_enemies|I||10|||1||Back attack
43|special_lateral_party|I||10|||1||Surprise attack
44|special_lateral_enemies|I||5|||1||Pincer attack
45|grid_location|E|Terrain_Depth|0|||1||Field depth
46|grid_top_y|I||120|||1||+Field depth, top Y
47|grid_elongation|I||392|||1||+Field depth, elongation
48|grid_inclination|I||16000|||1||+Field depth, inclination
=EasyRPG Player
200|easyrpg_damage_in_percent|B||0|||||Damage in percent
201|easyrpg_damage_can_kill|B||0|||||Damage can kill
#Chipset
1|name|T|||||||Name
2|chipset_name|T|ChipSet||||||Tileset graphic
11|animation_type|E|Chipset_AnimType|0|||||Autotile animation: Sequence
12|animation_speed|B|Chipset_AnimSpeed|0|||||Autotile animation: Speed
3|terrain_data|V|Int16||||||Terrain
4|passable_data_lower|V|UInt8||||||Passability: Lower layer
5|passable_data_upper|V|UInt8||||||Passability: Upper layer
#CommonEvent
1|name|T|||||||Name
11|trigger|E|CommonEvent_Trigger|5|||||Trigger
12|switch_flag|B||0|||||Condition switch
13|switch_id|R|Switch|1|||||+Condition switch, switch
22|event_commands|C||||21|||Event commands
#Switch
1|name|T|||||||Name
#Variable
1|name|T|||||||Name
#Sound
1|name|T|Sound|(OFF)|||||File
3|volume|I||100|||||Volume
4|tempo|I||100|||||Tempo
5|balance|I||50|||||Balance
#Music
1|name|T|Music|(OFF)|||||File
2|fadein|I||0|||||Fade in (ms)
3|volume|I||100|||||Volume
4|tempo|I||100|||||Tempo
5|balance|I||50|||||Balance
#TestBattler
1|actor_id|R|Actor|1|||||Actor
2|level|I||1|||||Level
11|weapon_id|R|Item|0|||||Weapon
12|shield_id|R|Item|0|||||Shield
13|armor_id|R|Item|0|||||Body
14|helmet_id|R|Item|0|||||Head
15|accessory_id|R|Item|0|||||Accessory
#System
=Pictures
17|title_name|T|Title||||||Title graphic
18|gameover_name|T|GameOver||||||Game over graphic
19|system_name|T|System||||||Window graphic
20|system2_name|T|System2||||1||Battle UI skin
71|message_stretch|E|System_Stretch|0|||||Window background
72|font_id|E|System_Font|0|||||Font
111|show_title|B||1|||1||Title graphic: Use
99|show_frame|B||0|||1||Screen frame
100|frame_name|T|Frame||||1||+Screen frame, graphic
101|invert_animations|B||0|||1||Flip assets if facing the other direction
=Vehicles
11|boat_name|T|CharSet||||||Vehicle graphic: Boat
14|boat_index|I||0|||||+Vehicle graphic: Boat, position
12|ship_name|T|CharSet||||||Vehicle graphic: Ship
15|ship_index|I||0|||||+Vehicle graphic: Ship, position
13|airship_name|T|CharSet||||||Vehicle graphic: Airship
16|airship_index|I||0|||||+Vehicle graphic: Airship, position
=Starting party
22|party|V|Int16|[1]||21||Actor|Initial party
=Menu
27|menu_commands|V|Int16|[1]||26|1|System_MenuCommand|Menu commands
97|equipment_setting|E|System_EquipmentSetting|0|||1||Items restricted by
=Music
31|title_music|S|Music||||||Music: Title screen
32|battle_music|S|Music||||||Music: Battle
33|battle_end_music|S|Music||||||Music: Battle end
34|inn_music|S|Music||||||Music: Inn
35|boat_music|S|Music||||||Music: Boat
36|ship_music|S|Music||||||Music: Ship
37|airship_music|S|Music||||||Music: Airship
38|gameover_music|S|Music||||||Music: Game over
=Sounds
41|cursor_se|S|Sound||||||Sound effects: Cursor SE
42|decision_se|S|Sound||||||Sound effects: Select
43|cancel_se|S|Sound||||||Sound effects: Cancel
44|buzzer_se|S|Sound||||||Sound effects: Buzzer
45|battle_se|S|Sound||||||Sound effects: Battle start
46|escape_se|S|Sound||||||Sound effects: Escape
47|enemy_attack_se|S|Sound||||||Sound effects: Enemy attack
48|enemy_damaged_se|S|Sound||||||Sound effects: Enemy damage
49|actor_damaged_se|S|Sound||||||Sound effects: Actor damage
50|dodge_se|S|Sound||||||Sound effects: Evasion
51|enemy_death_se|S|Sound||||||Sound effects: Enemy collapse
52|item_se|S|Sound||||||Sound effects: Use item
=Screen changes
61|transition_out|E|System_FadeOut|0|||||Transfer player: Fadeout screen
62|transition_in|E|System_FadeIn|0|||||Transfer player: Fadein screen
63|battle_start_fadeout|E|System_FadeOut|0|||||Battle start: Fadeout screen
64|battle_start_fadein|E|System_BattleFadeIn|0|||||Battle start: Fadein screen
65|battle_end_fadeout|E|System_FadeOut|0|||||Battle end: Fadeout screen
66|battle_end_fadein|E|System_BattleFadeIn|0|||||Battle end: Fadein screen
=Battle test
84|battletest_background|T|Backdrop||||||Battle test: Background
85|battletest_data|A|TestBattler||||||Battle test: Party
94|battletest_terrain|R|Terrain|0|||||Battle test: Terrain
95|battletest_formation|E|System_BattleFormation|0|||||Battle test: Formation
96|battletest_condition|E|System_BattleCondition|0|||||Battle test: Condition
98|battletest_alt_terrain|R|Terrain|-1|||1||Battle test: Second terrain
=Kept by the editor
10|ldb_id|I||0|||||RPG Maker version
91|save_count|I||0|||||Times saved
81|selected_condition|I||0|||||State last shown
82|selected_hero|R|Actor|0|||||Actor last shown
=EasyRPG Player
200|easyrpg_alternative_exp|E|System_Experience|0|||||EXP formula
201|easyrpg_battle_options|V|Int16|[0,1,2]||||System_BattleOption|Battle options
202|easyrpg_max_actor_hp|I||-1|||||Actor maximum HP
203|easyrpg_max_enemy_hp|I||-1|||||Enemy maximum HP
211|easyrpg_max_actor_sp|I||-1|||||Actor maximum MP
212|easyrpg_max_enemy_sp|I||-1|||||Enemy maximum MP
204|easyrpg_max_damage|I||-1|||||Maximum damage
205|easyrpg_max_exp|I||-1|||||Maximum EXP
206|easyrpg_max_level|I||-1|||||Maximum level
213|easyrpg_max_stat_base_value|I||-1|||||Maximum base statistic
214|easyrpg_max_stat_battle_value|I||-1|||||Maximum battle statistic
208|easyrpg_max_item_count|I||-1|||||Most items carried
207|easyrpg_max_savefiles|I||15|||||Save slots
209|easyrpg_variable_min_value|I||0|||||Variable minimum
210|easyrpg_variable_max_value|I||0|||||Variable maximum
218|easyrpg_default_actorai|E|Actor_AutoBattle|-1|||||Actors' auto battle
219|easyrpg_default_enemyai|E|Enemy_Behavior|-1|||||Enemies' behavior
215|easyrpg_use_rpg2k_battle_system|B||0|||1||RPG Maker 2000 battle system
216|easyrpg_battle_use_rpg2ke_strings|B||0|||1||RPG Maker 2000 battle messages
217|easyrpg_use_rpg2k_battle_commands|B||0|||1||RPG Maker 2000 battle commands
#Terms
=Battle
1|encounter|T|||||||Enemy appeared
2|special_combat|T|||||||Preemptive attack~Chance for preemptive attack
3|escape_success|T|||||||Escaped successfully
4|escape_failure|T|||||||Failed to escape
5|victory|T|||||||Battle won~Victory
6|defeat|T|||||||Battle lost~Annihilated
7|exp_received|T|||||||Experience earned
8|gold_recieved_a|T|||||||Money obtained~Money obtained (part 1)
9|gold_recieved_b|T|||||||Money obtained (part 2)
10|item_recieved|T|||||||Item obtained~Obtain item
11|attacking|T|||||||Normal attack
12|enemy_critical|T|||||||Critical hit on actor
13|actor_critical|T|||||||Critical hit on enemy
14|defending|T|||||||Defending
15|observing|T|||||||Waiting
16|focus|T|||||||Charging
17|autodestruction|T|||||||Self-destructing
18|enemy_escape|T|||||||Enemy escape
19|enemy_transform|T|||||||Enemy transform
20|enemy_damaged|T|||||||Enemy hurt
21|enemy_undamaged|T|||||||Enemy not hurt
22|actor_damaged|T|||||||Actor hurt
23|actor_undamaged|T|||||||Actor not hurt
24|skill_failure_a|T|||||||Special skill A failed
25|skill_failure_b|T|||||||Special skill B failed
26|skill_failure_c|T|||||||Special skill C failed
27|dodge|T|||||||Physical attack missed
28|use_item|T|||||||Item used
29|hp_recovery|T|||||||HP/MP recovery
30|parameter_increase|T|||||||Stat increased
31|parameter_decrease|T|||||||Stat decreased
32|enemy_hp_absorbed|T|||||||HP/MP absorb. from enemy
33|actor_hp_absorbed|T|||||||HP/MP absorb. from actor
34|resistance_increase|T|||||||Element up
35|resistance_decrease|T|||||||Element down
36|level_up|T|||||||Level up
37|skill_learned|T|||||||New skill learned~Learning a new skill
38|battle_start|T|||||1||Battle start
39|miss|T|||||1||Attack failed
101|battle_fight|T|||||||Battle commands: Fight
102|battle_auto|T|||||||Battle commands: Autobattle
103|battle_escape|T|||||||Battle commands: Escape
104|command_attack|T|||||||Battle commands: Attack
105|command_defend|T|||||||Battle commands: Defend
106|command_item|T|||||||Battle commands: Items
107|command_skill|T|||||||Battle commands: Skills
=Shop
41|shop_greeting1|T|||||||Shop message A: Choose action
42|shop_regreeting1|T|||||||Shop message A: Choose action (after first time)
43|shop_buy1|T|||||||Shop message A: Buy
44|shop_sell1|T|||||||Shop message A: Sell
45|shop_leave1|T|||||||Shop message A: Cancel
46|shop_buy_select1|T|||||||Shop message A: Purchasing item
47|shop_buy_number1|T|||||||Shop message A: Number of purchased items~Shop message A: Number of items to purchase
48|shop_purchased1|T|||||||Shop message A: Purchase completed
49|shop_sell_select1|T|||||||Shop message A: Selling item
50|shop_sell_number1|T|||||||Shop message A: Number of sold items~Shop message A: Number of items to sell
51|shop_sold1|T|||||||Shop message A: Transaction completed~Shop message A: Sale completed
54|shop_greeting2|T|||||||Shop message B: Choose action
55|shop_regreeting2|T|||||||Shop message B: Choose action (after first time)
56|shop_buy2|T|||||||Shop message B: Buy
57|shop_sell2|T|||||||Shop message B: Sell
58|shop_leave2|T|||||||Shop message B: Cancel
59|shop_buy_select2|T|||||||Shop message B: Purchasing item~Shop message B: Buying item
60|shop_buy_number2|T|||||||Shop message B: Number of purchased items~Shop message B: Number of items to buy
61|shop_purchased2|T|||||||Shop message B: Purchase completed~Shop message B: Finish buying
62|shop_sell_select2|T|||||||Shop message B: Selling item~Shop message B: Choose item to sell
63|shop_sell_number2|T|||||||Shop message B: Number of sold items~Shop message B: Choose how much to sell
64|shop_sold2|T|||||||Shop message B: Transaction completed~Shop message B: Finished selling
67|shop_greeting3|T|||||||Shop message C: Choose action
68|shop_regreeting3|T|||||||Shop message C: Choose action (after first time)
69|shop_buy3|T|||||||Shop message C: Buy
70|shop_sell3|T|||||||Shop message C: Sell
71|shop_leave3|T|||||||Shop message C: Cancel
72|shop_buy_select3|T|||||||Shop message C: Purchasing item~Shop message C: Buying item
73|shop_buy_number3|T|||||||Shop message C: Number of purchased items~Shop message C: Number of items to buy
74|shop_purchased3|T|||||||Shop message C: Purchase completed~Shop message C: Finish buying
75|shop_sell_select3|T|||||||Shop message C: Selling item~Shop message C: Choose item to sell
76|shop_sell_number3|T|||||||Shop message C: Number of sold items~Shop message C: Choose how much to sell
77|shop_sold3|T|||||||Shop message C: Transaction completed~Shop message C: Finished selling
=Inn
80|inn_a_greeting_1|T|||||||Inn message A: Inn choice~Inn message A: Inn choice (part 1)
81|inn_a_greeting_2|T|||||||Inn message A: Inn choice (part 2)
82|inn_a_greeting_3|T|||||||Inn message A: Inn choice (line 2)~Inn message A: Inn choice (part 3)
83|inn_a_accept|T|||||||Inn message A: Stay
84|inn_a_cancel|T|||||||Inn message A: Leave
85|inn_b_greeting_1|T|||||||Inn message B: Inn choice~Inn message B: Inn choice (part 1)
86|inn_b_greeting_2|T|||||||Inn message B: Inn choice (part 2)
87|inn_b_greeting_3|T|||||||Inn message B: Inn choice (line 2)~Inn message B: Inn choice (part 3)
88|inn_b_accept|T|||||||Inn message B: Stay
89|inn_b_cancel|T|||||||Inn message B: Leave
=Menu
108|menu_equipment|T|||||||Equipment
110|menu_save|T|||||||Save
112|menu_quit|T|||||||End game
118|status|T|||||1||Status
119|row|T|||||1||Change row
120|order|T|||||1||Change order
121|wait_on|T|||||1||Wait ON
122|wait_off|T|||||1||Wait OFF
=Statistics
92|possessed_items|T|||||||Possession
93|equipped_items|T|||||||Equipped~Equipped count
95|gold|T|||||||Currency
123|level|T|||||||Level
124|health_points|T|||||||HP
125|spirit_points|T|||||||MP
126|normal_status|T|||||||Normal
127|exp_short|T|||||||Experience (abbr.)
128|lvl_short|T|||||||Level (abbr.)
129|hp_short|T|||||||HP (abbr.)
130|sp_short|T|||||||MP (abbr.)
131|sp_cost|T|||||||MP cost
132|attack|T|||||||Attack
133|defense|T|||||||Defense
134|spirit|T|||||||Mind
135|agility|T|||||||Agility
136|weapon|T|||||||Weapon
137|shield|T|||||||Shield
138|armor|T|||||||Body
139|helmet|T|||||||Head
140|accessory|T|||||||Accessory
=Files
114|new_game|T|||||||New game
115|load_game|T|||||||Continue
117|exit_game|T|||||||Shutdown
146|save_game_message|T|||||||Choose file to save
147|load_game_message|T|||||||Choose file to load
148|file|T|||||||Choose save file
151|exit_game_message|T|||||||End game confirmation
152|yes|T|||||||Yes
153|no|T|||||||No
=EasyRPG Player
200|easyrpg_item_number_separator|T|||||||Item number separator
201|easyrpg_skill_cost_separator|T|||||||Skill cost separator
202|easyrpg_equipment_arrow|T|||||||Equipment arrow
203|easyrpg_status_scene_name|T|||||1||Status screen: Name
204|easyrpg_status_scene_class|T|||||1||Status screen: Class
205|easyrpg_status_scene_title|T|||||1||Status screen: Nickname
206|easyrpg_status_scene_condition|T|||||1||Status screen: Condition
207|easyrpg_status_scene_front|T|||||1||Status screen: Front
208|easyrpg_status_scene_back|T|||||1||Status screen: Back
209|easyrpg_order_scene_confirm|T|||||1||Order screen: Confirm
210|easyrpg_order_scene_redo|T|||||1||Order screen: Redo
211|easyrpg_battle2k3_double_attack|T|||||1||Battle messages: Double attack
212|easyrpg_battle2k3_defend|T|||||1||Battle messages: Defend
213|easyrpg_battle2k3_observe|T|||||1||Battle messages: Observe
214|easyrpg_battle2k3_charge|T|||||1||Battle messages: Charge
215|easyrpg_battle2k3_selfdestruct|T|||||1||Battle messages: Self-destruct
216|easyrpg_battle2k3_escape|T|||||1||Battle messages: Escape
217|easyrpg_battle2k3_special_combat_back|T|||||1||Battle messages: Back attack and pincer attack
218|easyrpg_battle2k3_skill|T|||||1||Battle messages: Skill
219|easyrpg_battle2k3_item|T|||||1||Battle messages: Item
=Maniac Patch
161|maniac_item_received_a|T|||||||Item obtained (part 1)
162|maniac_level_up_a|T|||||||Level up (part 1)
163|maniac_level_up_b|T|||||||Level up (part 3)
164|maniac_level_up_c|T|||||||Level up (part 4)
165|maniac_exp_received_a|T|||||||Experience earned (part 1)
166|maniac_skill_learned_a|T|||||||New skill learned (part 1)
#BattleCommands
7|battle_type|E|BattleCommands_BattleType|0|||||Battle screen interface
2|placement|E|BattleCommands_Placement|0|||||Configuration
6|row|E|BattleCommands_RowShown|0|||||Actor row
20|window_size|E|BattleCommands_WindowSize|0|||||Window
24|transparency|B||0|||||Window: Transparent
10|commands|A|BattleCommand||||||Battle commands
=When the party falls
15|death_handler|B|BattleCommands_Death|0|||1||Death handler
16|death_event|R|CommonEvent|1|||||+Death handler, common event
25|death_teleport|B||0|||||Transfer player after death
26|death_teleport_id|R|Map|1|||||+Transfer player after death, map
27|death_teleport_x|I||0|||||+Transfer player after death, X
28|death_teleport_y|I||0|||||+Transfer player after death, Y
29|death_teleport_face|E|BattleCommands_Facing|0|||||+Transfer player after death, facing
=Not used
4|death_handler_unused|B||0|||1||Unused flag 1
9|unused_display_normal_parameters|B||1|||||Unused flag 2
=EasyRPG Player
200|easyrpg_default_atb_mode|E|SaveSystem_AtbMode|0|||1||ATB mode
201|easyrpg_enable_battle_row_command|B||1|||1||Row command
202|easyrpg_sequential_order|B||0|||1||Take turns in order
203|easyrpg_disable_row_feature|B||0|||1||Disable rows
204|easyrpg_fixed_actor_facing_direction|E|BattleCommands_Flipped|0|||1||Actor facing
205|easyrpg_fixed_enemy_facing_direction|E|BattleCommands_Flipped|0|||1||Enemy facing
#BattleCommand
1|name|T|||||||Name
2|type|E|BattleCommand_Type|0|||||Type
#BattlerAnimation
1|name|T|||||1||Name
2|speed|E|BattlerAnimation_Speed|20|||1||Animation display speed
=Poses
10|poses|A|BattlerAnimationPose||||1||Poses
=Weapons
11|weapons|A|BattlerAnimationWeapon||||1||Weapons
#BattlerAnimationPose
1|name|T|||||1||Pose label
2|battler_name|T|BattleCharSet||||1||Graphic
3|battler_index|I||0|||1||Graphic, position
4|animation_type|E|BattlerAnimationPose_AnimType|0|||1||Animation type
5|battle_animation_id|R|Animation|1|||1||Battle animation
#BattlerAnimationWeapon
1|name|T|||||1||Name
2|weapon_name|T|BattleWeapon||||1||Graphic
3|weapon_index|I||0|||1||Graphic, position
#BattlerAnimationItemSkill
3|type|E|BattlerAnimationItemSkill_AnimType|0|||1||Animation type
4|weapon_animation_id|R|BattlerAnimationWeapon|0|||1||Weapon
5|movement|E|BattlerAnimationItemSkill_Movement|0|||1||Movement
6|after_image|E|BattlerAnimationItemSkill_Afterimage|0|||1||Afterimage
7|attacks|I||0|||1||Attacks
8|ranged|B||0|||1||Ranged weapon
9|ranged_animation_id|R|BattlerAnimationWeapon|0|||1||Ranged graphic
12|ranged_speed|E|BattlerAnimationItemSkill_Speed|0|||1||Ranged speed
13|battle_animation_id|R|Animation|1|||1||Battle animation
14|pose|R|BattlerAnimationPose|3|||1||Pose
2|unknown02|I||0|||1||Unknown
#StringVariable
1|name|T|||||||Name
%Skill_Type
0|Normal
1|Teleport
2|Escape
3|Switch
%Skill_Scope
0|Single enemy
1|All enemies
2|The user
3|One ally
4|All allies
%Skill_FailureMessage
0|Special skill A failed
1|Special skill B failed
2|Special skill C failed
3|Physical attack missed
%Skill_SpType
0|MP
1|%
%Actor_AutoBattle
-1|Default
0|RPG_RT
1|RPG_RT+
2|Attack
%Enemy_Behavior
-1|Default
0|RPG_RT
1|RPG_RT+
%Item_Type
0|Normal goods
1|Weapon
2|Shield
3|Body
4|Head
5|Accessory
6|Medicine
7|Book
8|Seed
9|Special
10|Switch
%Item_Hands
0|One-handed
1|Two-handed
%Item_Scope
0|One ally
1|All allies
%Item_Message
0|Default item message~Same as normal items
1|Activated skill message~Based on activated skill settings
%Item_Trajectory
0|Straight
1|Return
%Item_Target
0|Single
1|Center
2|Simultaneous
3|Sequential
%States_Effect
0|Inflict
1|Remove
%EnemyAction_Kind
0|Basic action
1|Skills
2|Transform
%EnemyAction_Basic
0|Normal attack
1|Double attack
2|Defend
3|Observe battle
4|Charge up
5|Self-destruct
6|Escape
7|No action
%EnemyAction_ConditionType
0|Always
1|Switch
2|Turn count
3|Group size
4|Monster HP
5|Monster MP
6|Average party level~Average actor level
7|Actor's health
%Troop_Configuration
0|Manual
1|Automatic
%Attribute_Type
0|Physical
1|Magical
%State_Persistence
0|Ends after battle
1|Persists after battle
%State_Restriction
0|None
1|Cannot move
2|Attack an enemy
3|Attack an ally
%State_AffectType
0|Halved
1|Double
2|No change
%State_ChangeType
0|Decrease
1|Increase
2|No change
%Animation_Scope
0|Single
1|Screen
%Animation_Position
0|Head
1|Center
2|Feet
%AnimationTiming_FlashScope
0|None
1|Target
2|Screen
%AnimationTiming_ScreenShake
0|None
1|Target
2|Screen
%Terrain_BushDepth
0|Normal
1|Lower third is transparent
2|Lower half is transparent
3|Semi-transparent
%Terrain_BGAssociation
0|Battle background
1|Background
%Terrain_Depth
0|Shallow
1|Deep
%Chipset_AnimType
0|1-2-3-2
1|1-2-3
%Chipset_AnimSpeed
0|Slow
1|Fast
%CommonEvent_Trigger
3|Autorun
4|Parallel process
5|Call
6|Battle start
7|Parallel process in battle
%System_MenuCommand
1|Items
2|Skills
3|Equipment
4|Save
5|Status
6|Row
7|Order
8|Wait
%System_BattleOption
0|Fight
1|Autobattle
2|Escape
3|Win
4|Lose
%System_Stretch
0|Stretch to fit
1|Tiled pattern
%System_Font
0|RPG2000
1|RPG2000G
%System_EquipmentSetting
0|Actors
1|Class
%System_FadeOut
0|Fadeout screen
1|Random blocks across screen
2|Random blocks from above
3|Random blocks from below
4|Close blinds
5|Horizontal blinds
6|Vertical blinds
7|Inwards
8|Center outwards
9|Scroll up
10|Scroll down
11|Scroll left
12|Scroll right
13|Horizontal split
14|Vertical split
15|Quadrisection
16|Zoom in
17|Mosaic
18|Raster scroll
19|Cut out
20|Instantaneous
%System_FadeIn
0|Fade in
1|Random blocks across screen
2|Random blocks from above
3|Random blocks from below
4|Open blinds
5|Horizontal blinds
6|Vertical blinds
7|Inwards
8|Center outwards
9|Scroll from bottom
10|Scroll up
11|Scroll right
12|Scroll left
13|Join horizontally
14|Join vertically
15|Omnidirectional
16|Zoom out
17|Mosaic
18|Raster scroll
19|Cut in
%System_BattleFadeIn
0|Fade in
1|Random blocks across screen
2|Random blocks from above
3|Random blocks from below
4|Open blinds
5|Horizontal blinds
6|Vertical blinds
7|Inwards
8|Center outwards
9|Scroll from bottom~Scroll down
10|Scroll up
11|Scroll right
12|Scroll left
13|Join horizontally
14|Join vertically~Vertical join
15|Omnidirectional
16|Zoom out
17|Mosaic
18|Raster scroll
19|Cut in
%System_BattleFormation
0|Terrain
1|Loose
2|Tight
%System_BattleCondition
0|None
1|Initiative
2|Back attack
3|Surround attack
4|Pincer attack
%System_Experience
0|Default
1|RPG Maker 2000
2|RPG Maker 2003
%BattleCommands_BattleType
0|Type A
1|Type B
2|Type C
%BattleCommands_Placement
0|Manual
1|Automatic
%BattleCommands_RowShown
0|Front
1|Back
%BattleCommands_WindowSize
0|Large window
1|Small window
%BattleCommands_Death
0|Game over
1|Call common event
%BattleCommands_Facing
0|Retain
1|Up
2|Right
3|Down
4|Left
%BattleCommands_Flipped
0|Normal
1|Always flipped
2|Never flipped
%SaveSystem_AtbMode
0|Active
1|Wait
%BattleCommand_Type
0|Attack
1|Skill
2|Skill subset
3|Defend
4|Item
5|Escape
6|Link to event
%BattlerAnimation_Speed
20|Slow
14|Medium
8|Fast
%BattlerAnimationPose_AnimType
0|Character
1|Battle animation
%BattlerAnimationItemSkill_AnimType
0|Weapon
1|Battle animation
%BattlerAnimationItemSkill_Movement
0|None
1|Step forward
2|Jump forward
3|Move to target
%BattlerAnimationItemSkill_Afterimage
0|None
1|Add
%BattlerAnimationItemSkill_Speed
0|Fast
1|Medium
2|Slow
&TroopPageCondition_Flags
Switch|
Switch 2|
Variable|
Turn No.|
Party HP|
Enemy HP|
Actor HP|
Enemy turn count|1
Actor turn count|1
Battle command|1
&Terrain_Flags
Preemptive attack|1
Back attack|1
Surprise attack|1
Pincer attack|1
""";
}
