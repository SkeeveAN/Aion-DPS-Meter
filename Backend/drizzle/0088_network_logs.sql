-- Network logs (the debug recording file, gzipped, in parts) of members of one legion (Akatsuki on Kaisinel) who switched it on; purged by the server (see routes/networkLogs.ts).
CREATE TABLE `network_logs` (
	`id` integer PRIMARY KEY AUTOINCREMENT NOT NULL,
	`received_at` text DEFAULT (current_timestamp) NOT NULL,
	`upload_id` text NOT NULL,
	`part` integer NOT NULL,
	`parts` integer NOT NULL,
	`file_name` text NOT NULL,
	`client_version` text DEFAULT '' NOT NULL,
	`character_name` text NOT NULL,
	`guild` text NOT NULL,
	`client_server_id` integer,
	`game_server` text,
	`ip_hash` text NOT NULL,
	`raw_bytes` integer NOT NULL,
	`bytes` integer NOT NULL,
	`marks` text,
	`data` blob NOT NULL
);
--> statement-breakpoint
CREATE UNIQUE INDEX `network_logs_upload_part_idx` ON `network_logs` (`upload_id`,`part`);
--> statement-breakpoint
CREATE INDEX `network_logs_received_idx` ON `network_logs` (`received_at`);
