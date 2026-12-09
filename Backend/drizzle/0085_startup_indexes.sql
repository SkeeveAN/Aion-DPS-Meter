-- Three more narrow indexes for what the backend and its statistics ask right after a start (found with the slow-statement log, 2026-12-09):
-- the client versions of the last 30 days (50 s in a cold start: the wide upload rows were read one by one), the players per status (13 s), and the queue of the archive job
-- (19 s in the backend itself, 100 s after the start). The old (received_at, ip_hash) index is a prefix of the new one and goes.
CREATE INDEX `uploads_received_at_ip_version_idx` ON `uploads` (`received_at`,`ip_hash`,`client_version`);--> statement-breakpoint
DROP INDEX `uploads_received_at_ip_idx`;--> statement-breakpoint
CREATE INDEX `player_nc_character_status_idx` ON `player_nc_character` (`status`);--> statement-breakpoint
CREATE INDEX `uploads_archive_queue_idx` ON `uploads` (`id`,`received_at`) WHERE status = 'merged' and raw_payload_json <> '' and raw_payload_gz is null;
