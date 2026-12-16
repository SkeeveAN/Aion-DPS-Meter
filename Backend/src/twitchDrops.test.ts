import { test } from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { mergeCampaigns, parseDropsNotice, statusOf } from "./twitchDrops.js";

const fixture = (name: string) => (JSON.parse(readFileSync(new URL(`./fixtures/${name}`, import.meta.url), "utf8")) as { article: { content: { content: string } } }).article.content.content;

test("global notice: two campaigns with day ranges and every reward row", () => {
  const { claimBy, campaigns } = parseDropsNotice(fixture("nc-twitch-drops-global.json"), "g", "2026-09-30T15:00:00.000Z");
  assert.equal(campaigns.length, 2);
  const [early, launch] = campaigns;
  assert.equal(early.name, "Advanced Access Rewards");
  assert.equal(early.dateOnly, true);
  assert.equal(early.startAt, "2026-09-30T07:00:00.000Z");
  assert.equal(early.endAt, "2026-10-05T06:59:00.000Z");
  assert.deepEqual(early.rewards.map((r) => [r.minutes, r.qty]), [[15, 1], [30, 1], [45, 2], [60, 3], [120, 5000], [240, 10], [360, 1], [480, 1]]);
  assert.equal(launch.name, "Global Launch Rewards");
  assert.equal(launch.endAt, "2026-10-17T06:59:00.000Z");
  assert.deepEqual(launch.rewards.map((r) => r.minutes), [60, 120, 180, 240, 360, 480, 600]);
  assert.equal(launch.rewards[1].name, "Skin Chest x10 (Bound)");
  assert.equal(launch.rewards[1].qty, 1);
  assert.equal(claimBy, "2026-10-31T06:59:00.000Z");
});

test("war for atreia notice: three periods, explicit times, a TBD start falls back to the heading's days", () => {
  const { campaigns } = parseDropsNotice(fixture("nc-twitch-drops-war-for-atreia.json"), "w", "2026-10-02T19:00:00.000Z");
  assert.equal(campaigns.length, 3);
  assert.deepEqual(campaigns.map((c) => c.part), [1, 2, 3]);
  assert.ok(campaigns.every((c) => c.name === "War For Atreia"));
  assert.equal(campaigns[0].startAt, "2026-10-02T19:00:00.000Z");
  assert.equal(campaigns[0].endAt, "2026-10-05T06:59:00.000Z");
  assert.equal(campaigns[0].dateOnly, false);
  assert.equal(campaigns[1].startAt, "2026-10-07T17:00:00.000Z");
  assert.equal(campaigns[2].dateOnly, true);
  assert.equal(campaigns[2].startAt, "2026-10-12T07:00:00.000Z");
  assert.deepEqual(campaigns[2].rewards.map((r) => [r.name, r.qty]), [["Odyle Energy (Bound)", 4], ["Skin Chest x10 (Bound)", 1], ["Resurrection Spiritstone (Bound)", 15], ["Leather Crop Fit", 1]]);
});

test("halloween notice: 'All Channels' without a colon, the period comes from the Event Schedule, the name from the title", () => {
  const { claimBy, campaigns } = parseDropsNotice(fixture("nc-twitch-drops-halloween.json"), "h", "2026-10-28T14:00:00.000Z", "Global Halloween Twitch Drops: October 28 - November 3 PT");
  assert.equal(campaigns.length, 1);
  const [c] = campaigns;
  assert.equal(c.name, "Halloween");
  assert.equal(c.startAt, "2026-10-28T17:00:00.000Z");
  assert.equal(c.endAt, "2026-11-04T07:59:00.000Z");
  assert.equal(c.dateOnly, false);
  assert.deepEqual(c.rewards.map((r) => [r.minutes, r.name, r.qty]), [[60, "Resurrection Spiritstone (Bound)", 15], [120, "Appearance Change Voucher (Bound)", 1], [240, "Customization Voucher (Bound)", 3], [360, "Odyle Energy (Bound)", 4], [480, "Chubby Panda (Helm)", 1]]);
  assert.equal(claimBy, "2026-11-18T07:59:00.000Z");
});

test("a notice without tables gives no campaigns", () => {
  assert.deepEqual(parseDropsNotice("<p>Hello Daevas, last chance to earn rewards.</p>", "x", "2026-10-04T06:00:00.000Z").campaigns, []);
});

test("the reminder repeats two tables: merged, the version with clock times wins and nothing is listed twice", () => {
  const notices = [
    ["nc-twitch-drops-global.json", "2026-09-30T15:00:00.000Z"],
    ["nc-twitch-drops-war-for-atreia.json", "2026-10-02T19:00:00.000Z"],
    ["nc-twitch-drops-reminder.json", "2026-10-04T06:00:00.000Z"],
  ].map(([file, postedAt], i) => ({ postedAt, campaigns: parseDropsNotice(fixture(file), `n${i}`, postedAt).campaigns }));
  const merged = mergeCampaigns(notices);
  assert.deepEqual(merged.map((c) => `${c.name}${c.part ? ` ${c.part}` : ""}`), ["Advanced Access Rewards", "War For Atreia 1", "Global Launch Rewards", "War For Atreia 2", "War For Atreia 3"]);
  assert.equal(merged[0].startAt, "2026-09-30T13:00:00.000Z");
  assert.equal(merged[0].dateOnly, false);
});

test("status for the meter icon: running while one is live, the latest start grows with a new campaign, nothing running after the end", () => {
  const notices = [
    ["nc-twitch-drops-global.json", "2026-09-30T15:00:00.000Z"],
    ["nc-twitch-drops-war-for-atreia.json", "2026-10-02T19:00:00.000Z"],
  ].map(([file, postedAt], i) => ({ postedAt, campaigns: parseDropsNotice(fixture(file), `n${i}`, postedAt).campaigns }));
  const merged = mergeCampaigns(notices);
  const during = statusOf(merged, Date.parse("2026-10-11T18:00:00Z"));
  assert.equal(during.running, true);
  assert.equal(during.latest, Date.parse("2026-10-07T17:00:00Z") / 1000); // "War For Atreia" part 2 is the newest started one
  assert.equal(during.endsAt, "2026-10-17T06:59:00.000Z");
  // part 3 starts on 12 Oct (Pacific time): the latest start moves on, which is what makes the badge light up again
  assert.equal(statusOf(merged, Date.parse("2026-10-12T08:00:00Z")).latest, Date.parse("2026-10-12T07:00:00Z") / 1000);
  assert.deepEqual(statusOf(merged, Date.parse("2026-10-20T00:00:00Z")).running, false);
  assert.deepEqual(statusOf([], Date.now()), { running: false, latest: null, endsAt: null });
});

test("December notice: the period comes from 'PST: ... to ...', and a '30 m' row is a row", () => {
  const html = "<p>Hello Daevas,</p><p>With Season 2 brawling its way into Atreia, you will have the opportunity to earn in-game rewards by watching participating AION 2 Twitch streams during the event period.</p><p>You can claim and check the progress of ongoing Twitch Drops here.</p><p>\u25a0 Event Schedule</p><p>PST: December 16, 2026 (Wed) at 09:00 to January 5, 2027 (Tue) at 23:59</p><p>CET: December 16, 2026 (Wed) at 18:00 to January 6, 2027 (Wed) at 08:59</p><p>\u25a0 Event Details</p><p>All Channels</p><p>Watch Time</p><p>Reward</p><p>Qty</p><p>30 m</p><p>Resurrection Spiritstone (Bound)</p><p>x15</p><p>1 hr</p><p>Customization Voucher (Bound)</p><p>x3</p><p>2 hr</p><p>Appearance Change Voucher (7 Days) (Bound)</p><p>x1</p><p>4 hr</p><p>Soul Codex: Reset (Bound)</p><p>x6</p><p>6 hr</p><p>Odyle Energy (Bound)</p><p>x8</p><p>8 hr</p><p>Sync Stone (Bound)</p><p>x3</p><p>10 hr</p><p>Frosty Snowman (Shoulder)</p><p>x1</p><p>Check out our Twitch Drops FAQ for more details.</p><p>\u25a0 Important Note:</p><p>\u2022 Claim the Twitch Drops from your inventory before January 19, 2027 at 23:59 PST / January 20, 2027 at 08:59 CET.</p>";
  const { campaigns } = parseDropsNotice(html, "d", "2026-12-16T15:30:00.000Z", "Twitch Drops: December 16 to January 5 (PST)");
  assert.equal(campaigns.length, 1);
  assert.equal(campaigns[0].startAt, "2026-12-16T17:00:00.000Z");
  assert.equal(campaigns[0].endAt, "2027-01-06T07:59:00.000Z");
  assert.deepEqual(campaigns[0].rewards[0], { minutes: 30, name: "Resurrection Spiritstone (Bound)", qty: 15 });
  assert.equal(campaigns[0].rewards.length, 7);
});
