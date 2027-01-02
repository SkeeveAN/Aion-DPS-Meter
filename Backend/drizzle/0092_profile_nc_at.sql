-- When NC's official page last brought a profile of the player's own client up to date: the newer of the two sources is shown, and the page says which one it is.
ALTER TABLE `player_profiles` ADD `nc_at` text;
