-- Two European servers get the spelling of the game's own English text (ServerName_1311_desc / _1315_desc): Tahavatha and Kasaka. The server rows and the matchmaking rows
-- had the French spelling (Tahabata, Kasika) that NC's notices use. The slugs of players and legions are assigned once and kept, so no link changes.
UPDATE `servers` SET `fingerprint` = 'aion2:europe-tahavatha', `display_name` = 'Europe - Tahavatha'
WHERE `fingerprint` = 'aion2:europe-tahabata' AND NOT EXISTS (SELECT 1 FROM `servers` WHERE `fingerprint` = 'aion2:europe-tahavatha');
--> statement-breakpoint
UPDATE `servers` SET `fingerprint` = 'aion2:europe-kasaka', `display_name` = 'Europe - Kasaka'
WHERE `fingerprint` = 'aion2:europe-kasika' AND NOT EXISTS (SELECT 1 FROM `servers` WHERE `fingerprint` = 'aion2:europe-kasaka');
--> statement-breakpoint
UPDATE `server_matchmaking` SET `elyos_server` = 'Tahavatha' WHERE `elyos_server` = 'Tahabata';
--> statement-breakpoint
UPDATE `server_matchmaking` SET `elyos_server` = 'Kasaka' WHERE `elyos_server` = 'Kasika';
--> statement-breakpoint
UPDATE `server_matchmaking_abyss` SET `server1` = 'Tahavatha' WHERE `server1` = 'Tahabata';
--> statement-breakpoint
UPDATE `server_matchmaking_abyss` SET `server1` = 'Kasaka' WHERE `server1` = 'Kasika';
--> statement-breakpoint
UPDATE `server_matchmaking_abyss` SET `server2` = 'Tahavatha' WHERE `server2` = 'Tahabata';
--> statement-breakpoint
UPDATE `server_matchmaking_abyss` SET `server2` = 'Kasaka' WHERE `server2` = 'Kasika';
