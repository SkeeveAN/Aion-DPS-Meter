-- The count of players per class (the site's statistics, every five minutes) reads this index alone instead of the whole table of participants.
CREATE INDEX `encounter_participants_class_player_idx` ON `encounter_participants` (`class_name`,`player_id`);
