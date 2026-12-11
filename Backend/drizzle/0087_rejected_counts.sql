-- Turned-away uploads are kept as a count per day, uploader and reason instead of as full rows with their payloads (138 MB of the database, 2,500 rows, three
-- quarters of them fights of one second). The count still shows who sends many of them.
CREATE TABLE `rejected_counts` (
	`day` text NOT NULL,
	`ip_hash` text NOT NULL,
	`code` text NOT NULL,
	`count` integer DEFAULT 0 NOT NULL,
	`first_at` text NOT NULL,
	`last_at` text NOT NULL,
	PRIMARY KEY(`day`, `ip_hash`, `code`)
);
--> statement-breakpoint
CREATE INDEX `rejected_counts_ip_idx` ON `rejected_counts` (`ip_hash`,`day`);
