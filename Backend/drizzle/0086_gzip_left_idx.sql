-- The archive job looks for gzips that still sit in the uploads table itself ("where raw_payload_gz is not null order by id"). Once they are all moved the answer is empty, but
-- without an index the query still read every wide row of the table to find that out: 60 seconds in the backend itself on a cold start (2026-12-09). The index holds only the
-- rows that are left (none, when the job has caught up), so the query is instant.
CREATE INDEX `uploads_gzip_left_idx` ON `uploads` (`id`) WHERE raw_payload_gz is not null;
