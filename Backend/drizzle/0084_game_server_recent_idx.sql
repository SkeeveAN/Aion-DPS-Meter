-- The server-status page asks, at every start of the backend, which game servers the clients reported in the last 14 days. The old index (game_server, client_server_id) did not
-- carry received_at, so the query read the wide rows of uploads one by one: 60 seconds on the 200-IOPS server, during which the backend answered nothing (2026-12-09).
-- With received_at in the index the query is answered from the index alone; the old index is a prefix of the new one and goes.
CREATE INDEX `uploads_game_server_recent_idx` ON `uploads` (`game_server`,`client_server_id`,`received_at`) WHERE game_server is not null;--> statement-breakpoint
DROP INDEX `uploads_game_server_idx`;
