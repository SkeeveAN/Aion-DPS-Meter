import { after, test } from "node:test";
import assert from "node:assert/strict";
import { openTestDb } from "./testDb.js";

// DATABASE_PATH must be set before db/client.ts is first imported (see matching/merge.test.ts).

const { db, sqlite } = await openTestDb();
after(() => sqlite.close());

const { processUpload } = await import("./matching/merge.js");
const { players, playerProfiles, playerNcCharacter } = await import("./db/schema.js");
const { buildProfileView, buildCharacterView, mergeCharacter, upsertProfile, upsertNcProfile, profileSchema, zenitStage, plainEnchantCapOf } = await import("./profile.js");
const { uploadSchema } = await import("./uploadSchema.js");
const { eq } = await import("drizzle-orm");

function participant(name: string, extra: Record<string, unknown> = {}) {
  return {
    name,
    className: "Gladiator",
    faction: "",
    isSelf: name === "Aahz",
    totalDamage: 50_000,
    dps: 400,
    idps: 400,
    estimated: false,
    totalHealing: 0,
    hps: 0,
    damageTaken: 0,
    damageAbsorbed: 0, stagger: 0,
    shieldsGiven: [],
    buffs: [],
    skills: [{ skill: "Rending Blow", hits: 20, critHits: 3, total: 50_000, min: 1000, max: 4000 }],
    healSkills: [],
    ...extra,
  };
}

function aion2Upload(participants: ReturnType<typeof participant>[]) {
  return {
    clientVersion: "test",
    mode: "",
    game: "aion2" as const,
    bossNpcName: "Training Dummy",
    startedAt: "2026-10-01T01:00:00.000Z",
    endedAt: "2026-10-01T01:02:00.000Z",
    serverFingerprint: "aion2:193.202.112.97:13328",
    participants,
  };
}

const selfProfile = {
  source: "self" as const,
  level: 34,
  classId: 1,
  classBits: 2,
  gear: [
    { slot: 1, itemId: 110150026, enchant: 16 }, // Wind Breeze Greatsword (a test value: +15 with one Zenit stage)
    // Aulamus' Earrings as the in-game tooltip showed them (2026-10-09): stones Block, Angriffskraft, Zusatzausweichen, Verteidigung
    // (the third one an empty slot here), rolled MP 96, MP-Regeneration 23, Angriffskraft 24, Ausweichen 24 and a stat the data does not know.
    {
      slot: 11,
      itemId: 310230052,
      enchant: 10,
      stones: [{ stat: 255, tier: 2 }, { stat: 317, tier: 2 }, { stat: 0, tier: 0 }, { stat: 307, tier: 1 }],
      stats: [{ stat: 199, value: 96 }, { stat: 200, value: 23 }, { stat: 317, value: 24 }, { stat: 312, value: 24 }, { stat: 99999, value: 5 }],
      godstone: 19950016,
      skillBonuses: [{ skill: 11170000, level: 1 }],
    },
    { slot: 17, itemId: 215250001, enchant: 4 }, // Noble Belt +4
    { slot: 22, itemId: 311040001, enchant: 3 }, // Revelation Amulet +3
  ],
  skills: [
    { id: 11010000, level: 12, baseLevel: 10 }, // Rending Blow 10+2
    { id: 11010340, level: 12, baseLevel: 10 }, // its variant - not listed twice
    { id: 11730000, level: 11, baseLevel: 10 },
  ],
  daevanion: [{ board: 11, nodes: [110113, 110065, 110095, 999999999] }], // start, HP node, Rending Blow +1, unknown
  species: [
    // Fera as the pet window showed it: level 7 (31800 / 40000), LP 43, Fera attack 5, PvE accuracy 27.
    { id: 3, level: 7, progress: 31800, effects: [{ page: 1, slot: 1, stat: 401, value: 5 }, { page: 1, slot: 0, stat: 193, value: 43 }, { page: 1, slot: 2, stat: 110, value: 27 }] },
    // Cognia is maxed; Endurance is a percent stat (145 = 1.45 %); 99999 is a stat the data does not know yet.
    { id: 2, level: 10, progress: 0, effects: [{ page: 1, slot: 0, stat: 50, value: 14 }, { page: 1, slot: 6, stat: 445, value: 145 }, { page: 1, slot: 7, stat: 99999, value: 3 }] },
  ],
};

function playerId(name: string): number {
  return db.select().from(players).where(eq(players.name, name)).get()!.id;
}

test("an Aion 2 upload carries guild and profile into the player's page data", () => {
  processUpload(aion2Upload([participant("Aahz", { guild: "Akatsuki", faction: "Elyos", profile: selfProfile })]));
  const view = buildProfileView(playerId("Aahz"));
  assert.ok(view);
  assert.equal(view.source, "self");
  assert.equal(view.level, 34);
  assert.equal(view.className, "Gladiator");
  assert.equal(view.faction, "Elyos");
  assert.equal(db.select().from(players).where(eq(players.name, "Aahz")).get()!.guild, "Akatsuki");
});

test("the profile resolves item names, enchants, skill levels and Daevanion effects from ids", () => {
  const view = buildProfileView(playerId("Aahz"))!;
  const belt = view.gear.find((g) => g.name === "Noble Belt");
  assert.deepEqual([belt?.enchant, belt?.slotName], [4, "Belt"]);
  assert.equal(view.gear.find((g) => g.name === "Revelation Amulet")?.enchant, 3);
  assert.equal(view.gear.find((g) => g.name === "Wind Breeze Greatsword")?.itemLevel, 26);
  assert.ok(view.averageItemLevel && view.averageItemLevel > 0);

  // Base entries only: the variant 11010340 would repeat "Rending Blow".
  assert.equal(view.skills.filter((s) => s.name === "Rending Blow").length, 1);
  const rending = view.skills.find((s) => s.name === "Rending Blow")!;
  assert.deepEqual([rending.level, rending.baseLevel], [12, 10]);

  const nezekan = view.daevanion[0];
  assert.equal(nezekan.name, "Nezekan");
  assert.equal(nezekan.activeNodes, 3); // start node not counted; the unknown id is
  assert.equal(nezekan.knownNodes, 2);
  assert.equal(nezekan.stats.HPMax, 100);
  assert.deepEqual(nezekan.skillBonuses.map((b) => [b.name, b.value]), [["Rending Blow", 1]]);
  // The map carries every node of the board (locked ones too), with the unlocked ones flagged.
  assert.equal(nezekan.cells.length, 89); // 88 nodes + the start node
  assert.equal(nezekan.cells.filter((c) => c[4] === 1).length, 3); // start + the two known nodes
});

test("the profile names the mana stones and rolled stats of a piece in the client's languages", () => {
  const view = buildProfileView(playerId("Aahz"))!;
  const earring = view.gear.find((g) => g.slot === 11)!;
  assert.deepEqual(earring.stones?.map((k) => [k.stat, k.name, k.tier]), [[255, "Block", 2], [317, "Attack", 2], [0, "", 0], [307, "Defense", 1]]);
  // amounts from the client's stone table for a low piece (Aulamus' Earrings, level 76): Block green 10, Attack green 3, Defense white 10
  assert.deepEqual(earring.stones?.map((k) => k.value), [10, 3, null, 10]);
  assert.equal(earring.godstone?.names?.de, "Götterstein: Aulvicars Zauber");
  assert.deepEqual(earring.skillBonuses?.map((k) => [k.name, k.names?.de, k.level]), [["Overhead Slam", "Abwärtsschlag", 1]]);
  assert.equal(earring.stones?.[1].names?.de, "Angriffskraft");
  assert.deepEqual(earring.stats?.map((k) => [k.name, k.value]), [["MP", 96], ["Natural MP Regen", 23], ["Attack", 24], ["Evasion", 24], ["Stat 99999", 5]]);
  assert.equal(earring.stats?.[1].names?.de, "MP-Regeneration (Natürlich)");
  // Zenit: the weapon's enchant byte 16 is +15 with one stage (derived orange values only for the main hand); 24 stays untouched
  const upgraded = zenitStage(16);
  assert.deepEqual([upgraded, zenitStage(15), zenitStage(20), zenitStage(21), zenitStage(24)], [1, 0, 5, 0, 0]);
  const weapon = view.gear.find((g) => g.slot === 1)!;
  assert.deepEqual([weapon.enchant, weapon.zenit, weapon.zenitBonus], [16, 1, { attack: 10, damageBoostPercent: 1 }]);
  assert.equal(earring.zenit, 0);
  assert.equal(earring.zenitBonus, null);
  // a piece an older client uploaded carries no stone data at all - not an empty list
  const belt = view.gear.find((g) => g.name === "Noble Belt")!;
  assert.deepEqual([belt.stones, belt.stats, belt.godstone, belt.skillBonuses], [null, null, null, null]);
  // anything that is not a stone/stat list is rejected rather than stored
  assert.throws(() => profileSchema.parse({ source: "self", gear: [{ slot: 1, itemId: 5, enchant: 0, stones: [{ stat: -1, tier: 2 }] }] }));
});

test("the profile carries the species knowledge with stat names in the game client's languages", () => {
  const view = buildProfileView(playerId("Aahz"))!;
  assert.deepEqual(view.species.map((k) => [k.key, k.level, k.progress]), [["cognia", 10, 0], ["fera", 7, 31800]]); // sorted by id
  const fera = view.species[1];
  assert.equal(fera.names.de, "Fera");
  assert.deepEqual(fera.effects.map((e) => [e.slot, e.name, e.value]), [[0, "HP", 43], [1, "Fera Attack", 5], [2, "PvE Accuracy", 27]]); // sorted by slot
  assert.equal(fera.effects[1].names?.de, "Angriffskraft (Fera)");
  const cognia = view.species[0];
  assert.deepEqual(cognia.effects.map((e) => [e.name, e.percent]), [["Boss Attack", false], ["Endurance", true], ["Stat 99999", false]]);
});

test("a profile merely seen on another player never replaces the player's own, and empty ones are dropped", () => {
  const id = playerId("Aahz");
  upsertProfile(id, { source: "seen", classId: 4, classBits: 1, gear: [{ slot: 1, itemId: 110150026, enchant: 0 }], skills: [], daevanion: [] });
  assert.equal(buildProfileView(id)!.source, "self");
  assert.equal(buildProfileView(id)!.level, 34);

  processUpload(aion2Upload([participant("Aahz"), participant("Stranger", { profile: { source: "seen", classId: 8, classBits: 2, gear: [{ slot: 3, itemId: 210340023, enchant: 0 }] } })]));
  const stranger = buildProfileView(playerId("Stranger"))!;
  assert.equal(stranger.source, "seen");
  assert.equal(stranger.className, "Chanter");
  assert.equal(stranger.gear[0].name, "Faith Helm");

  processUpload(aion2Upload([participant("Aahz"), participant("Nobody", { profile: { source: "seen", gear: [] } })]));
  assert.equal(buildProfileView(playerId("Nobody")), null);
});

test("a seen profile without equipment keeps the pieces stored before", () => {
  processUpload(aion2Upload([participant("Aahz"), participant("Wanderer")]));
  const id = playerId("Wanderer");
  upsertProfile(id, { source: "seen", classId: 5, classBits: 1, level: 40, gear: [{ slot: 1, itemId: 110150026, enchant: 0 }] });
  upsertProfile(id, { source: "seen", classId: 5, classBits: 1, level: 45, gear: [] });
  const view = buildProfileView(id)!;
  assert.equal(view.level, 45);
  assert.equal(view.gear.length, 1);
});

test("a newer own upload replaces the old one but keeps skills and boards when it carries none", () => {
  const id = playerId("Aahz");
  upsertProfile(id, profileSchema.parse({ source: "self", level: 35, classId: 1, classBits: 2, gear: [{ slot: 1, itemId: 110150026, enchant: 0 }] }));
  const view = buildProfileView(id)!;
  assert.equal(view.level, 35);
  assert.equal(view.gear.length, 1);
  assert.equal(view.skills.length >= 2, true);
  assert.equal(view.daevanion.length, 1);
});

test("the account key of an own upload is stored, kept by a later upload without one and ignored for a seen profile", () => {
  const id = playerId("Aahz");
  const key = () => db.select({ k: playerProfiles.accountKey }).from(playerProfiles).where(eq(playerProfiles.playerId, id)).get()?.k;
  upsertProfile(id, profileSchema.parse({ source: "self", level: 35, classId: 1, classBits: 2, accountKey: "0123456789abcdef" }));
  assert.equal(key(), "0123456789abcdef");
  upsertProfile(id, profileSchema.parse({ source: "self", level: 36, classId: 1, classBits: 2 }));
  assert.equal(key(), "0123456789abcdef");
  assert.equal(profileSchema.safeParse({ source: "self", accountKey: "$qcxVk1UFBpf" }).success, false); // the raw key is never accepted
  assert.equal(JSON.stringify(buildProfileView(id)).includes("0123456789abcdef"), false);
});

test("titles, pet circles and board counts of a seen player are stored and resolved", () => {
  processUpload(
    aion2Upload([
      participant("Aahz"),
      participant("Window", {
        profile: {
          source: "seen",
          classId: 1,
          classBits: 2,
          gear: [{ slot: 1, itemId: 110150026, enchant: 0 }],
          titles: [{ slot: 1, titleId: 12010050 }, { slot: 2, titleId: 12030003 }, { slot: 3, titleId: 12010061 }],
          pets: [{ species: 3, level: 7, kinds: [3, 2, 4, 2, 1, 3, 3] }, { species: 2, level: 7, kinds: [3, 3, 3, 2, 1, 3, 3] }],
          boardCounts: [{ board: 11, count: 63 }],
        },
      }),
    ]),
  );
  const view = buildProfileView(playerId("Window"))!;
  assert.deepEqual(view.titles.map((t) => [t.slot, t.names.de, t.grade]), [[1, "Fallen aktiviert", "Legend"], [2, "Heiliger Verterons", "Unique"], [3, "Durch die Hölle und zurück", "Unique"]]);
  assert.deepEqual(view.pets.map((k) => [k.key, k.kinds.join("")]), [["cognia", "3332133"], ["fera", "3242133"]]);
  assert.equal(view.boards[0].board, 11);
  assert.equal(view.boards[0].count, 62); // the window counts the start node
});

test("character profiles are accepted for Aion 2 only", () => {
  const classic = { ...aion2Upload([participant("Anna", { profile: selfProfile })]), game: "aion" as const, serverFingerprint: "70.0.0.150:10241" };
  assert.equal(uploadSchema.safeParse(classic).success, false);
  assert.equal(uploadSchema.safeParse(aion2Upload([participant("Aahz", { profile: selfProfile })])).success, true);
  // 25 pieces were seen on a real character: that must pass.
  const real = { ...selfProfile, gear: Array.from({ length: 25 }, (_, i) => ({ slot: i + 5, itemId: 1000 + i, enchant: 0 })) };
  assert.equal(uploadSchema.safeParse(aion2Upload([participant("Aahz", { profile: real })])).success, true);
  // Bounds: a profile may not carry an absurd amount of data.
  const huge = { ...selfProfile, gear: Array.from({ length: 70 }, (_, i) => ({ slot: i, itemId: 1000 + i, enchant: 0 })) };
  assert.equal(uploadSchema.safeParse(aion2Upload([participant("Aahz", { profile: huge })])).success, false);
});

test("through the real routes: upload with a profile, then the player endpoint returns it resolved", async () => {
  const { buildServer } = await import("./server.js");
  const app = await buildServer();
  try {
    const payload = {
      ...aion2Upload([
        participant("Routey", { guild: "Akatsuki", faction: "Elyos", serverId: 1304, isSelf: true, profile: selfProfile }),
        participant("Seen", { faction: "Elyos", serverId: 1304, isSelf: false, profile: { source: "seen", classId: 7, classBits: 2, gear: [{ slot: 1, itemId: 110150026, enchant: 0 }] } }),
      ]),
      startedAt: "2026-10-01T03:00:00.000Z",
      endedAt: "2026-10-01T03:02:00.000Z",
      bossMaxHp: 100_000, // uploads only count for a killed boss: the damage must cover its hit points
    };
    const upload = await app.inject({ method: "POST", url: "/api/uploads", payload });
    assert.equal(upload.statusCode, 200, upload.body);

    const id = db.select().from(players).where(eq(players.name, "Routey")).get()!.id;
    const response = await app.inject({ url: `/api/players/${id}` });
    assert.equal(response.statusCode, 200);
    const body = response.json();
    assert.equal(body.player.guild, "Akatsuki");
    assert.equal(body.profile.className, "Gladiator");
    assert.equal(body.profile.gear.find((g: { name: string }) => g.name === "Noble Belt").enchant, 4);
    assert.equal(body.profile.daevanion[0].name, "Nezekan");
    assert.equal(body.profile.skills.find((s: { name: string }) => s.name === "Blood Absorption").level, 11);
    // Skill names come with the game client's translations (de, en, es, fr, ja, ko, pt, ru).
    assert.ok(body.profile.skills.some((s: { names?: { de?: string } }) => typeof s.names?.de === "string" && s.names.de.length > 0));

    const seenId = db.select().from(players).where(eq(players.name, "Seen")).get()!.id;
    const seen = (await app.inject({ url: `/api/players/${seenId}` })).json();
    assert.equal(seen.profile.source, "seen");
    assert.equal(seen.profile.className, "Cleric");
    assert.equal(seen.profile.skills.length, 0);

    // A player without any profile still answers, with profile: null.
    const none = (await app.inject({ url: `/api/players/${playerId("Aahz")}` })).json();
    assert.ok(none.profile === null || typeof none.profile === "object");
  } finally {
    await app.close();
  }
});

test("players without a boss fight: POST /api/uploads/profiles stores profiles and no encounter", async () => {
  const { buildServer } = await import("./server.js");
  const { encounters } = await import("./db/schema.js");
  const app = await buildServer();
  try {
    const before = db.select().from(encounters).all().length;
    const payload = {
      clientVersion: "0.9.0",
      game: "aion2",
      serverFingerprint: "aion2:test:13328",
      participants: [
        { name: "Solo", className: "Gladiator", faction: "Elyos", serverId: 1304, guild: "Akatsuki", isSelf: true, profile: selfProfile },
        { name: "Passerby", className: "Cleric", faction: "Elyos", serverId: 1304, isSelf: false, profile: { source: "seen", classId: 7, classBits: 2, gear: [{ slot: 1, itemId: 110150026, enchant: 0 }] } },
      ],
    };
    const ok = await app.inject({ method: "POST", url: "/api/uploads/profiles", payload });
    assert.equal(ok.statusCode, 200, ok.body);
    assert.equal(db.select().from(encounters).all().length, before);

    const id = db.select().from(players).where(eq(players.name, "Solo")).get()!.id;
    const body = (await app.inject({ url: `/api/players/${id}` })).json();
    assert.equal(body.player.guild, "Akatsuki");
    assert.equal(body.profile.className, "Gladiator");

    const noSelf = await app.inject({ method: "POST", url: "/api/uploads/profiles", payload: { ...payload, participants: [payload.participants[1]] } });
    assert.equal(noSelf.statusCode, 400);
    const classic = await app.inject({ method: "POST", url: "/api/uploads/profiles", payload: { ...payload, game: "aion" } });
    assert.equal(classic.statusCode, 400);
  } finally {
    await app.close();
  }
});

test("a player that only has a profile (no boss fight) is found by name search", async () => {
  const { buildServer } = await import("./server.js");
  const app = await buildServer();
  try {
    const payload = {
      clientVersion: "0.9.6",
      game: "aion2",
      serverFingerprint: "aion2:europe-kaisinel",
      serverName: "Europe - Kaisinel",
      participants: [{ name: "Aahzetta", className: "Gladiator", faction: "Elyos", serverId: 1304, guild: "Akatsuki", isSelf: true, profile: selfProfile }],
    };
    const up = await app.inject({ method: "POST", url: "/api/uploads/profiles", payload });
    assert.equal(up.statusCode, 200, up.body);

    const aion2 = (await app.inject({ url: "/api/players/search?q=AAHZETTA&game=aion2" })).json();
    assert.equal(aion2.length, 1);
    assert.equal(aion2[0].name, "Aahzetta");
    assert.equal(aion2[0].serverName, "Europe - Kaisinel");

    const any = (await app.inject({ url: "/api/players/search?q=aahzetta" })).json();
    assert.equal(any.length, 1);

    // exact name only: no partial names, no wildcards
    for (const q of ["aahzet", "%", "aahz%", "_"]) {
      assert.equal((await app.inject({ url: `/api/players/search?q=${encodeURIComponent(q)}` })).json().length, 0, q);
    }

    // and the player page answers with the profile although there is not a single fight
    const page = (await app.inject({ url: `/api/players/${aion2[0].id}` })).json();
    assert.equal(page.history.length, 0);
    assert.equal(page.profile.className, "Gladiator");
  } finally {
    await app.close();
  }
});

test("the class bits of a profile are no faction, and clients up to 0.27 still send them as \"faction\"", () => {
  const legacy = profileSchema.parse({ source: "seen", classId: 4, faction: 2, gear: [] });
  assert.equal(legacy.faction, 2);
  processUpload(aion2Upload([participant("Bitsy", { profile: { source: "seen", classId: 4, faction: 2, gear: [] } })]));
  const id = playerId("Bitsy");
  assert.equal(db.select().from(playerProfiles).where(eq(playerProfiles.playerId, id)).get()!.classBits, 2);
  assert.equal(buildProfileView(id)!.faction, null, "bits 2 on a profile without a fight faction says nothing about the faction");
});

test("the character window (attributes, wing, wing skin, active pet) is stored, resolved, and never wiped by an upload without it", () => {
  const attributes = { "1": 10, "2": 19, "4": 23, "5": 67, "6": 8, "7": 50, "8": 51, "9": 27, "10": 21, "11": 53, "13": 6, "14": 38, "15": 17, "16": 32, "17": 38 };
  const full = { source: "self", classId: 4, level: 45, gear: [], attributes, wingId: 30500200, wingSkinId: 30400400, activePet: 1124 };
  assert.equal(profileSchema.safeParse(full).success, true);
  assert.equal(profileSchema.safeParse({ source: "self", attributes: { abc: 1 } }).success, false);
  processUpload(aion2Upload([participant("Wingy", { profile: full })]));
  const id = playerId("Wingy");
  const view = buildProfileView(id)!;
  assert.deepEqual(view.attributes!.main.map((a) => [a.key, a.value]), [["str", 10], ["dex", 19], ["agi", 67], ["wis", 8], ["int", 0], ["con", 23]]);
  assert.deepEqual(view.attributes!.lords.map((a) => a.key), ["justice", "destruction", "death", "wisdom", "destiny", "space", "time", "life", "illusion", "freedom"]);
  assert.equal(view.attributes!.lords[0].value, 50);
  assert.equal(view.wing!.id, 30500200);
  assert.equal(view.wingSkin!.id, 30400400);
  assert.equal(view.wing!.grade, "Unique", "rarity comes from the client table");
  assert.equal(view.wingSkin!.grade, "Unique");
  assert.equal(view.activePet!.name, "Zaif");
  assert.equal(view.activePet!.icon, "Zaif_01");
  assert.equal(view.portraitUrl, null);

  // An older client's upload of the same character carries none of it: everything stays.
  upsertProfile(id, { source: "self", classId: 4, level: 46 });
  const after = buildProfileView(id)!;
  assert.equal(after.level, 46);
  assert.equal(after.attributes!.lords[0].value, 50);
  assert.equal(after.wing!.id, 30500200);
  assert.equal(after.activePet!.id, 1124);

  // Strangers show none of it.
  processUpload(aion2Upload([participant("Stranger", { profile: { source: "seen", classId: 4, level: 40, gear: [{ slot: 5, itemId: 1000, enchant: 0 }] } })]));
  const stranger = buildProfileView(playerId("Stranger"))!;
  assert.equal(stranger.attributes, null);
  assert.equal(stranger.wing, null);
  assert.equal(stranger.activePet, null);
});

test("migration 0040 adds the character columns with empty defaults", () => {
  const columns = sqlite.prepare("PRAGMA table_info(player_profiles)").all() as { name: string; notnull: number; dflt_value: string | null }[];
  const by = Object.fromEntries(columns.map((c) => [c.name, c]));
  assert.equal(by.attributes_json.dflt_value, "'{}'");
  assert.ok(by.wing_id && by.wing_skin_id && by.active_pet);
});

const clientRow = (extra: Record<string, unknown> = {}) => ({
  source: "self" as const, updatedAt: "2026-10-01 10:00:00", attributesJson: JSON.stringify({ 1: 99, 7: 1 }),
  wingId: 30500100, wingSkinId: null, activePet: 1001, activePetLevel: 9, ...extra,
});
const ncRow = (extra: Record<string, unknown> = {}) => ({
  fetchedAt: Date.UTC(2026, 9, 10), attributesJson: JSON.stringify({ 1: 10, 7: 50 }),
  wingId: 30500200, wingSkinId: 30400400, activePet: 1124, activePetLevel: 3, ...extra,
});

test("merge: the client's own data wins until NC's page was read an hour after it, NC fills what the client lacks", () => {
  const merged = mergeCharacter(clientRow(), ncRow({ fetchedAt: Date.UTC(2026, 9, 1, 10, 59) }));
  assert.equal(merged.characterSource, "client");
  assert.equal(merged.characterFetchedAt, "2026-10-01 10:00:00");
  assert.equal(merged.attributes?.main[0].value, 99, "STR from the client");
  assert.equal(merged.wing?.id, 30500100);
  assert.equal(merged.wingSkin?.id, 30400400, "no skin from the client: NC's");
  assert.equal(merged.activePet?.id, 1001);
  assert.equal(merged.activePet?.level, 9, "the pet's level comes with the pet");

  const later = mergeCharacter(clientRow(), ncRow({ fetchedAt: Date.UTC(2026, 9, 1, 11, 1), wingId: null }));
  assert.equal(later.characterSource, "nc");
  assert.equal(later.characterFetchedAt, "2026-10-01T11:01:00.000Z");
  assert.equal(later.attributes?.main[0].value, 10);
  assert.deepEqual([later.activePet?.id, later.activePet?.level], [1124, 3]);
  assert.equal(later.wing?.id, 30500100, "what the page lacks stays the client's");
  assert.equal(mergeCharacter(clientRow(), ncRow({ attributesJson: "{}" })).characterSource, "client", "a page without values replaces nothing");
});

test("merge: without client attributes NC is the source; a 'seen' profile does not count; nothing gives nulls", () => {
  const onlyNc = mergeCharacter(clientRow({ attributesJson: "{}", wingId: null, activePet: null, activePetLevel: null }), ncRow());
  assert.equal(onlyNc.characterSource, "nc");
  assert.equal(onlyNc.characterFetchedAt, "2026-10-10T00:00:00.000Z");
  assert.equal(onlyNc.attributes?.main[0].value, 10);
  assert.deepEqual([onlyNc.wing?.id, onlyNc.activePet?.id, onlyNc.activePet?.level], [30500200, 1124, 3]);
  assert.equal(mergeCharacter(clientRow({ source: "seen" }), ncRow()).characterSource, "nc");
  assert.equal(mergeCharacter(null, ncRow()).characterSource, "nc");
  const empty = mergeCharacter(null, ncRow({ attributesJson: "{}", wingId: null, wingSkinId: null, activePet: null }));
  assert.deepEqual([empty.attributes, empty.wing, empty.wingSkin, empty.activePet, empty.characterSource, empty.characterFetchedAt], [null, null, null, null, null, null]);
  assert.equal(mergeCharacter(null, null).characterSource, null);
});

test("a player without any profile still gets NC's character data; profile view carries the merged fields", () => {
  const id = playerId("Aahz");
  assert.equal(buildCharacterView(id).characterSource, null);
  db.insert(playerNcCharacter).values({ playerId: id, characterId: "AbCd1234=", ncServerId: 1304, attributesJson: JSON.stringify({ 1: 10 }), activePet: 1124, activePetLevel: 3, status: "ok", fetchedAt: 1000, nextTryAt: 2000 }).run();
  const view = buildProfileView(id)!;
  assert.equal(view.characterSource, "nc");
  assert.equal(view.activePet?.level, 3);
  const noProfile = playerId("Nobody");
  assert.equal(buildProfileView(noProfile), null);
  db.insert(playerNcCharacter).values({ playerId: noProfile, attributesJson: JSON.stringify({ 2: 7 }), status: "ok", fetchedAt: 1000, nextTryAt: 2000 }).run();
  assert.equal(buildCharacterView(noProfile).attributes?.main.find((a) => a.key === "dex")?.value, 7);
});

test("a profile from NC's page extends any profile and replaces a reading from the game that is more than an hour older, and the game's lists replace it", () => {
  const ncData = (n: number) => ({
    level: 45,
    classId: 1,
    titleId: null,
    gear: Array.from({ length: n }, (_, i) => ({ slot: i + 1, itemId: 110130050 + i, enchant: 3 })),
    skills: [{ id: 11020000, level: 14, baseLevel: 14, stigma: false, equipped: true }],
    boardCounts: [{ board: 11, count: 63 }],
    daevanion: [{ board: 11, nodes: [110113, 110033] }],
  });
  const DAY = 24 * 3_600_000;
  const setAge = (id: number, ms: number) => db.update(playerProfiles).set({ updatedAt: new Date(Date.now() - ms).toISOString().slice(0, 19).replace("T", " ") }).where(eq(playerProfiles.playerId, id)).run();

  // the player's own profile: extended (skills, boards), nothing of it touched, source and gear stay
  const self = playerId("Aahz");
  const selfGear = JSON.parse(db.select().from(playerProfiles).where(eq(playerProfiles.playerId, self)).get()!.gearJson) as unknown[];
  upsertNcProfile(self, ncData(25));
  const selfRow = () => db.select().from(playerProfiles).where(eq(playerProfiles.playerId, self)).get()!;
  assert.equal(selfRow().source, "self", "own profile stays its own");
  assert.equal((JSON.parse(selfRow().gearJson) as unknown[]).length, selfGear.length, "fresh: the gear is the client's");
  assert.equal((JSON.parse(selfRow().skillsJson) as unknown[]).length > 0, true, "what the profile lacked is filled in");
  const selfUpdated = selfRow().updatedAt;

  // 50 minutes old: still the client's (the page may be behind); 2 hours old: NC's gear and skills replace them, the source and the client-only lists stay
  setAge(self, 50 * 60_000);
  upsertNcProfile(self, ncData(25));
  assert.equal((JSON.parse(selfRow().gearJson) as unknown[]).length, selfGear.length, "50 minutes: the own profile holds");
  assert.equal(selfRow().ncAt, null);
  setAge(self, 2 * 3_600_000);
  const before = selfRow();
  upsertNcProfile(self, ncData(25));
  assert.equal(selfRow().source, "self");
  assert.equal((JSON.parse(selfRow().gearJson) as unknown[]).length, 25, "2 hours: NC's gear replaces it");
  assert.equal(selfRow().updatedAt, before.updatedAt, "the age stays the age of the client's reading");
  assert.equal(selfRow().speciesJson, before.speciesJson);
  assert.ok(selfRow().ncAt, "the page says that it shows NC's state");
  void selfUpdated;

  // an own profile the client read without gear: NC's gear fills it at once (fresh), the rest of it stays
  db.update(playerProfiles).set({ gearJson: "[]" }).where(eq(playerProfiles.playerId, self)).run();
  setAge(self, 10 * 60_000);
  const bare = selfRow();
  upsertNcProfile(self, ncData(25));
  assert.equal((JSON.parse(selfRow().gearJson) as unknown[]).length, 25, "empty gear is filled in even while the own profile holds");
  assert.equal(selfRow().source, "self");
  assert.equal(selfRow().updatedAt, bare.updatedAt, "filling in does not move the age");
  assert.equal(selfRow().speciesJson, bare.speciesJson);

  // a game profile: fresh -> extended only; after an hour -> replaced by NC's view
  processUpload(aion2Upload([participant("Aahz"), participant("NcSeen", { profile: { source: "seen", classId: 8, classBits: 2, gear: [{ slot: 3, itemId: 210340023, enchant: 0 }, { slot: 4, itemId: 210340024, enchant: 0 }] } })]));
  const seen = playerId("NcSeen");
  setAge(seen, 0); // a profile is as old as the fight it came with, and this one is of 1 October
  upsertNcProfile(seen, ncData(10));
  assert.equal(buildProfileView(seen)!.source, "seen", "fresh game profile stays");
  assert.equal(buildProfileView(seen)!.gear.length, 2);
  assert.equal(buildProfileView(seen)!.skills.length, 1, "but it gets NC's skills");
  setAge(seen, 3 * DAY);
  upsertNcProfile(seen, ncData(10));
  assert.equal(buildProfileView(seen)!.source, "nc", "later NC's view replaces it");
  assert.equal(buildProfileView(seen)!.gear.length, 10);
  assert.equal(buildProfileView(seen)!.level, 45);

  upsertProfile(seen, { source: "seen", classId: 8, gear: [{ slot: 3, itemId: 210340023, enchant: 0 }] });
  assert.equal(buildProfileView(seen)!.source, "nc", "a seen profile with fewer pieces than NC's does not replace it");
  upsertProfile(seen, { source: "seen", classId: 8, gear: Array.from({ length: 12 }, (_, i) => ({ slot: i + 1, itemId: 210340000 + i, enchant: 0 })) });
  const after = buildProfileView(seen)!;
  assert.equal(after.source, "seen");
  assert.equal(after.skills.length, 0, "nothing of NC's skill list is carried into a game profile");
});

test("boards of another class than the profile's are dropped: a twink's leftover never lands on the character", () => {
  const id = playerId("Aahz"); // a Gladiator (class 1): its boards are 11-18
  upsertProfile(id, profileSchema.parse({
    source: "self", level: 36, classId: 1, classBits: 2, gear: [{ slot: 1, itemId: 110150026, enchant: 0 }],
    daevanion: [{ board: 11, nodes: [110113, 110033] }, { board: 61, nodes: [610101] }, { board: 62, nodes: [620101] }],
    boardCounts: [{ board: 11, count: 2 }, { board: 61, count: 46 }],
  }));
  const row = db.select().from(playerProfiles).where(eq(playerProfiles.playerId, id)).get()!;
  assert.deepEqual((JSON.parse(row.daevanionJson) as { board: number }[]).map((b) => b.board), [11]);
  assert.deepEqual((JSON.parse(row.boardCountsJson) as { board: number }[]).map((b) => b.board), [11]);
});

test("skill presets: stored with the stone choices, shown only with more than one, replaced together with the skills", () => {
  processUpload(aion2Upload([participant("Presetty")]));
  const id = playerId("Presetty");
  const skill = (level: number, stones: number[]) => ({ id: 11020000, level, baseLevel: 10, stigma: false, equipped: true, stones });
  const stigma = (id2: number, level: number) => ({ id: id2, level, baseLevel: level, stigma: true, equipped: true, stones: [1, 2, 3, 4, 0] });
  upsertProfile(id, profileSchema.parse({
    source: "self", level: 45, classId: 1, classBits: 1,
    gear: [{ slot: 1, itemId: 110150026, enchant: 0 }],
    skills: [skill(17, [3, 2, 0]), stigma(11380000, 5)],
    presets: [
      { index: 1, active: false, seenAt: "2026-10-18T21:45:00Z", skills: [skill(17, [1, 4, 0]), stigma(11390000, 5)] },
      { index: 2, active: true, seenAt: "2026-10-18T21:49:00Z", skills: [skill(17, [3, 2, 0]), stigma(11380000, 5)] },
    ],
  }));
  const view = buildProfileView(id)!;
  assert.equal(view.presets.length, 2);
  assert.deepEqual(view.presets.map((p) => [p.index, p.active]), [[1, false], [2, true]]);
  const keen = view.presets[0].skills.find((s) => s.name === "Keen Strike")!;
  assert.deepEqual(keen.stones, [1, 4, 0]);
  assert.deepEqual(view.presets[1].skills.find((s) => s.name === "Keen Strike")!.stones, [3, 2, 0]);
  assert.equal(view.presets[0].skills.find((s) => s.stigma)?.name, "Rage Burst");
  assert.equal(view.presets[1].skills.find((s) => s.stigma)?.name, "Tenaciousness");
  assert.deepEqual(view.skills.find((s) => s.name === "Keen Strike")!.stones, [3, 2, 0]);

  // a single preset is what skills already shows
  upsertProfile(id, profileSchema.parse({ source: "self", skills: [skill(17, [1, 4, 0])], presets: [{ index: 1, active: true, skills: [skill(17, [1, 4, 0])] }] }));
  assert.equal(buildProfileView(id)!.presets.length, 0);
  // skills from an older client (no presets) drop the stored presets; an upload without skills keeps them
  upsertProfile(id, profileSchema.parse({ source: "self", skills: [skill(17, [3, 2, 0])], presets: [{ index: 1, active: false, skills: [skill(17, [1, 4, 0])] }, { index: 2, active: true, skills: [skill(17, [3, 2, 0])] }] }));
  upsertProfile(id, profileSchema.parse({ source: "self", level: 46 }));
  assert.equal(buildProfileView(id)!.presets.length, 2);
  upsertProfile(id, profileSchema.parse({ source: "self", skills: [skill(17, [3, 2, 0])] }));
  assert.equal(buildProfileView(id)!.presets.length, 0);
});

test("migration 0059 adds the presets column with an empty default", () => {
  const cols = sqlite.prepare("pragma table_info(player_profiles)").all() as { name: string; dflt_value: string | null }[];
  assert.equal(cols.find((c) => c.name === "presets_json")?.dflt_value, "'[]'");
});

test("a Brawler's class id (11) and class ranking (12) are taken: they cost whole fights until 2026-12-27", () => {
  const parsed = profileSchema.safeParse({ source: "self", classId: 11, ranks: [{ type: 4, scope: 12, rank: 40, points: 100, change: 0, grade: 1, at: "2026-12-27T10:00:00Z" }] });
  assert.ok(parsed.success);
  assert.equal(parsed.data.classId, 11);
  assert.equal(parsed.data.ranks[0]?.scope, 12);
});

test("own ranks: a new reading replaces the one of its type and scope, the others stay, an older one never wins", async () => {
  const { mergeRanks, profileSchema } = await import("./profile.js");
  const stored = JSON.stringify([
    { type: 1, scope: 0, rank: 100, at: "2026-10-23T10:00:00Z" },
    { type: 5, scope: 2, rank: 7, at: "2026-10-23T10:00:00Z" },
  ]);
  const merged = mergeRanks(stored, [
    { type: 1, scope: 0, rank: 90, at: "2026-10-23T12:00:00Z" },
    { type: 5, scope: 2, rank: 99, at: "2026-10-22T12:00:00Z" },
    { type: 3, scope: 0, rank: 5, at: "2026-10-23T12:00:00Z" },
  ]);
  assert.deepEqual(merged.map((r) => [r.type, r.scope, r.rank]), [[1, 0, 90], [3, 0, 5], [5, 2, 7]]);
  assert.ok(profileSchema.safeParse({ source: "self", ranks: [{ type: 1, scope: 0, rank: 1764, points: 92435, change: -16, grade: 18, stats: "{\"kill_count\":11}", at: "2026-10-23T12:00:00Z" }] }).success);
});

test("own Pantheon: a setup replaces the stored one of its preset, an empty one clears it, the owned list is replaced when sent, the view shows it", () => {
  const id = playerId("Aahz");
  // Nunzio's login (2026-10-27): preset 1 with eight decorations, eleven registered
  upsertProfile(id, profileSchema.parse({
    source: "self",
    level: 45,
    classId: 1,
    classBits: 2,
    pantheon: {
      presets: [{ preset: 1, slots: [{ slot: 1, id: 43 }, { slot: 2, id: 9 }, { slot: 3, id: 61 }, { slot: 13, id: 1008 }, { slot: 14, id: 1021 }, { slot: 15, id: 1004 }, { slot: 16, id: 1023 }, { slot: 17, id: 5015 }] }],
      owned: [5015, 9, 1006, 43, 61, 1004, 1001, 1002, 1008, 1021, 1023],
    },
  }));
  let view = buildProfileView(id)!;
  assert.equal(view.pantheon?.presets.length, 1);
  assert.equal(view.pantheon?.presets[0]!.slots.length, 8);
  assert.equal(view.pantheon?.owned.length, 11);
  // the sums the Pantheon window showed for exactly these eight decorations (screenshot 2026-10-27), in the window's order, named in the client's languages
  assert.deepEqual(view.pantheon?.presets[0]!.totals.map((t) => [t.stat, t.value]), [["Illusion", 2], ["Life", 5], ["Destiny", 5], ["Wisdom", 2], ["Freedom", 18], ["Death", 36], ["Space", 18], ["Justice", 35], ["Time", 35]]);
  assert.equal(view.pantheon?.presets[0]!.totals.find((t) => t.stat === "Death")?.names.de, "Tod [Triniel]");
  assert.equal(view.pantheon?.presets[0]!.slots.find((k) => k.slot === 17)?.names.de, "Koloss: Manifestierte Schwinge der Behütung");
  assert.equal(view.pantheon?.owned.filter((d) => d.placed).length, 8);
  // the game sends preset 2 as empty after a tab change; preset 1 stays, the owned list stays when an upload brings none
  upsertProfile(id, profileSchema.parse({ source: "self", level: 45, classId: 1, classBits: 2, pantheon: { presets: [{ preset: 2, slots: [] }] } }));
  view = buildProfileView(id)!;
  assert.deepEqual(view.pantheon?.presets.map((p) => [p.preset, p.slots.length]), [[1, 8], [2, 0]]);
  assert.equal(view.pantheon?.owned.length, 11);
  // an upload without a Pantheon (an older client) keeps all of it; nonsense is rejected
  upsertProfile(id, profileSchema.parse({ source: "self", level: 45, classId: 1, classBits: 2 }));
  assert.equal(buildProfileView(id)!.pantheon?.presets.length, 2);
  assert.throws(() => profileSchema.parse({ source: "self", pantheon: { presets: [{ preset: 4, slots: [] }] } }));
  assert.throws(() => profileSchema.parse({ source: "self", pantheon: { presets: [{ preset: 1, slots: [{ slot: 18, id: 1 }] }] } }));
  // a character that never sent one has none
  assert.equal(buildProfileView(playerId("Stranger"))?.pantheon ?? null, null);
});

test("own action bars: replaced at every login, a page without slots is an unused preset, the view names the skills and takes the levels of the preset", () => {
  const id = playerId("Aahz");
  // the login of 2026-11-01 (Aahz): page 2 has Furorausbruch with Abwaertsschlag and Zerreissender Schlag stepping in, Verheerender Schlag in its own slot 7
  upsertProfile(id, profileSchema.parse({
    source: "self", level: 45, classId: 1, classBits: 2,
    skills: [{ id: 11390000, level: 15, baseLevel: 15 }, { id: 11170000, level: 19, baseLevel: 10 }, { id: 11010000, level: 17, baseLevel: 10 }],
    actionBars: { pages: [
      { page: 2, slots: [{ slot: 7, skill: 11100000, fallbacks: [] }, { slot: 1, skill: 11390000, fallbacks: [11170000, 11010000] }] },
      { page: 1, slots: [{ slot: 0, skill: 11020000 }] },
    ] },
  }));
  const bars = buildProfileView(id)!.actionBars;
  assert.deepEqual(bars?.pages.map((p) => [p.page, p.slots.length]), [[1, 1], [2, 2], [3, 0]]); // always three pages, the slots in order
  const furor = bars!.pages[1]!.slots[0]!;
  assert.equal(furor.slot, 1);
  assert.deepEqual(furor.fallbacks.map((f) => f.id), [11170000, 11010000]); // the priority order is kept
  assert.equal(furor.skill.names?.de, "Furorausbruch");
  assert.equal(furor.fallbacks[1]!.names?.de, "Zerreißender Schlag");
  assert.equal(furor.fallbacks[0]!.level, 19);
  assert.equal(furor.fallbacks[0]!.baseLevel, 10);
  assert.ok(furor.skill.icon);
  // a later login replaces all of it; an upload without bars (an older client) keeps them; nonsense is rejected
  upsertProfile(id, profileSchema.parse({ source: "self", level: 45, classId: 1, classBits: 2, actionBars: { pages: [{ page: 1, slots: [{ slot: 3, skill: 11290000, fallbacks: [] }] }] } }));
  assert.deepEqual(buildProfileView(id)!.actionBars?.pages.map((p) => [p.page, p.slots.length]), [[1, 1], [2, 0], [3, 0]]);
  upsertProfile(id, profileSchema.parse({ source: "self", level: 45, classId: 1, classBits: 2 }));
  assert.equal(buildProfileView(id)!.actionBars?.pages[0]!.slots[0]!.slot, 3);
  // the macros come with the login only: an upload whose pages carry none keeps the stored ones, an upload with macros replaces them all
  const bar = (macro?: { slot: number; delayMs: number }[]) => ({ source: "self", level: 45, classId: 1, classBits: 2, actionBars: { pages: [{ page: 1, slots: [{ slot: 3, skill: 11290000, fallbacks: [] }], ...(macro ? { macro } : {}) }] } });
  upsertProfile(id, profileSchema.parse(bar([{ slot: 3, delayMs: 10 }])));
  upsertProfile(id, profileSchema.parse(bar()));
  assert.equal(buildProfileView(id)!.actionBars?.pages[0]!.macro.length, 1);
  upsertProfile(id, profileSchema.parse(bar([{ slot: 3, delayMs: 25 }, { slot: 3, delayMs: 10 }])));
  assert.equal(buildProfileView(id)!.actionBars?.pages[0]!.macro.length, 2);
  assert.throws(() => profileSchema.parse({ source: "self", actionBars: { pages: [{ page: 4, slots: [] }] } }));
  assert.throws(() => profileSchema.parse({ source: "self", actionBars: { pages: [{ page: 1, slots: [{ slot: 24, skill: 1 }] }] } }));
  assert.throws(() => profileSchema.parse({ source: "self", actionBars: { pages: [{ page: 1, slots: [{ slot: 1, skill: 1, fallbacks: [1, 2, 3, 4] }] }] } }));
  // a character that never sent them has none, and another player's profile never takes them
  assert.equal(buildProfileView(playerId("Stranger"))?.actionBars ?? null, null);
  const other = playerId("Seen");
  upsertProfile(other, profileSchema.parse({ source: "seen", level: 45, classId: 1, actionBars: { pages: [{ page: 1, slots: [{ slot: 0, skill: 11020000 }] }] } }));
  assert.equal(buildProfileView(other)?.actionBars ?? null, null);
});

test("ability macro per preset: the quick slots in the order pressed, the view names the skill on each slot, an empty slot stays null, a page without one has none", () => {
  const id = playerId("Aahz");
  // Aahz, login of 2026-11-02: preset 2 presses slot 1 (Furorausbruch) then slot 7 (Verheerender Schlag), 10 ms apart; preset 3 slot 1 then slot 21
  upsertProfile(id, profileSchema.parse({
    source: "self", level: 45, classId: 1, classBits: 2,
    skills: [{ id: 11390000, level: 15, baseLevel: 15 }, { id: 11100000, level: 21, baseLevel: 10 }],
    actionBars: { pages: [
      { page: 1, slots: [{ slot: 1, skill: 11390000 }] },
      { page: 2, slots: [{ slot: 1, skill: 11390000 }, { slot: 7, skill: 11100000 }], macro: [{ slot: 1, delayMs: 10 }, { slot: 7, delayMs: 25 }] },
      { page: 3, slots: [{ slot: 1, skill: 11100000 }], macro: [{ slot: 1, delayMs: 10 }, { slot: 21, delayMs: 10 }] },
    ] },
  }));
  const pages = buildProfileView(id)!.actionBars!.pages;
  assert.deepEqual(pages[0]!.macro, []); // preset 1 has none
  assert.deepEqual(pages[1]!.macro.map((m) => [m.slot, m.delayMs, m.skill?.id]), [[1, 10, 11390000], [7, 25, 11100000]]);
  assert.equal(pages[1]!.macro[1]!.skill?.level, 21); // the level comes from the preset's skill list
  assert.equal(pages[1]!.macro[0]!.skill?.names?.de, "Furorausbruch");
  assert.deepEqual(pages[2]!.macro.map((m) => [m.slot, m.skill?.id ?? null]), [[1, 11100000], [21, null]]); // slot 21 is empty in this preset's bar
  // an upload without any macro (the client did not see the login) keeps the stored ones; one with macros replaces them all; nonsense is rejected
  upsertProfile(id, profileSchema.parse({ source: "self", level: 45, classId: 1, classBits: 2, actionBars: { pages: [{ page: 2, slots: [{ slot: 1, skill: 11390000 }] }] } }));
  assert.deepEqual(buildProfileView(id)!.actionBars!.pages.map((p) => p.macro.length), [0, 2, 2]);
  upsertProfile(id, profileSchema.parse({ source: "self", level: 45, classId: 1, classBits: 2, actionBars: { pages: [{ page: 2, slots: [{ slot: 1, skill: 11390000 }], macro: [{ slot: 1, delayMs: 10 }] }] } }));
  assert.deepEqual(buildProfileView(id)!.actionBars!.pages.map((p) => p.macro.length), [0, 1, 0]);
  assert.throws(() => profileSchema.parse({ source: "self", actionBars: { pages: [{ page: 1, slots: [], macro: [{ slot: 24, delayMs: 10 }] }] } }));
  assert.throws(() => profileSchema.parse({ source: "self", actionBars: { pages: [{ page: 1, slots: [], macro: [{ slot: 1, delayMs: -1 }] }] } }));
});

test("skills are listed in the game's own order, the same in every preset, not by level", () => {
  const id = playerId("Aahz");
  const low = { id: 11020000, level: 5, baseLevel: 5 }; // Scharfer Schlag
  const high = { id: 11100000, level: 21, baseLevel: 10 }; // Verheerender Schlag, learned later in the game's list
  upsertProfile(id, profileSchema.parse({
    source: "self", level: 45, classId: 1, classBits: 2,
    skills: [high, low],
    presets: [
      { index: 1, active: true, seenAt: "2026-11-01T10:00:00Z", skills: [high, low] },
      { index: 2, active: false, seenAt: "2026-11-01T09:00:00Z", skills: [low, { ...high, level: 8 }] },
    ],
  }));
  const view = buildProfileView(id)!;
  assert.deepEqual(view.skills.map((s) => s.id), [11020000, 11100000]);
  for (const preset of view.presets) assert.deepEqual(preset.skills.map((s) => s.id), [11020000, 11100000]);
});

test("an arcana piece of the own character keeps its experience, god stat and skill bonuses, named in the client's languages", () => {
  const id = playerId("Aahz");
  // Kompass of Vigor +2 as the in-game window showed it (2026-10-26): 600 experience, Vaizel 22, Klingenraserei +1, Schockaufhebung +2
  upsertProfile(id, profileSchema.parse({
    source: "self",
    level: 45,
    classId: 1,
    classBits: 2,
    gear: [
      { slot: 1, itemId: 110150026, enchant: 0 },
      { slot: 43, itemId: 810330001, enchant: 2, arcana: { exp: 600, god: 8, godValue: 22, skillBonuses: [{ skill: 11280000, level: 1 }, { skill: 11260000, level: 2 }] } },
    ],
  }));
  const view = buildProfileView(id)!;
  const compass = view.gear.find((g) => g.slot === 43)!;
  assert.deepEqual([compass.slotName, compass.enchant], ["Arcana", 2]);
  assert.deepEqual([compass.arcana?.exp, compass.arcana?.god, compass.arcana?.godValue], [600, 8, 22]);
  assert.deepEqual(compass.arcana?.skillBonuses.map((k) => [k.names?.de, k.level]), [["Klingenraserei", 1], ["Schockaufhebung", 2]]);
  // an ordinary piece and an arcana piece of an older client carry none
  assert.equal(view.gear.find((g) => g.slot === 1)!.arcana, null);
  // nonsense is rejected rather than stored
  assert.throws(() => profileSchema.parse({ source: "self", gear: [{ slot: 43, itemId: 810330001, enchant: 2, arcana: { exp: -1, god: 8, godValue: 22, skillBonuses: [] } }] }));
  assert.throws(() => profileSchema.parse({ source: "self", gear: [{ slot: 43, itemId: 810330001, enchant: 2, arcana: { exp: 1, god: 8, godValue: 22, skillBonuses: Array.from({ length: 9 }, () => ({ skill: 1, level: 1 })) } }] }));
});

test("own Odyle energy: the newest reading replaces the stored one, unknown numbers are 0, the items add up, an unfinished reading is marked", () => {
  const id = playerId("Aahz");
  upsertProfile(id, profileSchema.parse({
    source: "self",
    level: 45,
    classId: 1,
    classBits: 2,
    odyle: {
      count: 15,
      bonus: 1160,
      complete: true,
      stacks: [
        { item: 503700032, quantity: 1, place: 1, expiresMs: 1797404400000, unit: 10 },
        { item: 503700031, quantity: 1, place: 1, expiresMs: 1797404400000, unit: 40 },
      ],
    },
  }));
  let odyle = buildProfileView(id)!.odyle!;
  assert.deepEqual([odyle.count, odyle.bonus, odyle.items, odyle.complete], [15, 1160, 50, true]);
  // a client that started late: the energy is unknown (0), only what it saw arrive counts
  upsertProfile(id, profileSchema.parse({
    source: "self",
    level: 45,
    classId: 1,
    classBits: 2,
    odyle: { complete: false, stacks: [{ item: 503700031, quantity: 2, place: 1, unit: 40 }] },
  }));
  odyle = buildProfileView(id)!.odyle!;
  assert.deepEqual([odyle.count, odyle.bonus, odyle.items, odyle.complete], [0, 0, 80, false]);
  // an upload without the part keeps the stored reading
  upsertProfile(id, profileSchema.parse({ source: "self", level: 45, classId: 1, classBits: 2 }));
  assert.equal(buildProfileView(id)!.odyle!.items, 80);
});

test("a rank movement beyond a million and a title slot without an id no longer cost the whole profile", () => {
  const parsed = profileSchema.safeParse({
    source: "self",
    ranks: [{ type: 5, scope: 0, rank: 12, points: 100, change: 4294967, grade: 1, at: "2026-11-12T12:00:00Z" }, { type: 1, scope: 0, rank: 3, points: 9, change: -16, grade: 1, at: "2026-11-12T12:00:00Z" }],
    titles: [{ slot: 1, titleId: 0 }, { slot: 2, titleId: 12030003 }],
  });
  assert.ok(parsed.success);
  assert.deepEqual(parsed.data.ranks.map((r) => r.change), [0, -16]);
  assert.deepEqual(parsed.data.titles, [{ slot: 2, titleId: 12030003 }]);
});

test("an Epic piece is plain up to +20, the Zenit stages sit above that; gold pieces stop at +15", () => {
  // Epic (grade 5): +19 is a plain +19, 22 is +20 with two stages; gold (grade 4): 19 is +15 with four stages
  assert.deepEqual([zenitStage(19, 5), zenitStage(20, 5), zenitStage(22, 5), zenitStage(26, 5)], [0, 0, 2, 0]);
  assert.deepEqual([zenitStage(19, 4), zenitStage(15, 4), zenitStage(20, 4)], [4, 0, 5]);
  assert.equal(plainEnchantCapOf(210120011), 20); // Ancient Spirit Breastplate, Epic
  assert.equal(plainEnchantCapOf(210330051), 15); // Nuakum Helm, gold
});

// ---- the age of a reading: a fight can reach the server late (kept back by the client, or replayed from a log) ----

const at = (text: string) => Date.parse(`${text.replace(" ", "T")}Z`);
const reading = (source: "self" | "seen", level: number) => profileSchema.parse({ source, level, classId: 1, classBits: 2, gear: [{ slot: 1, itemId: 110150026, enchant: 0 }] });
const storedOf = (id: number) => {
  const r = db.select().from(playerProfiles).where(eq(playerProfiles.playerId, id)).get()!;
  return [r.source, r.level, r.updatedAt];
};
const newPlayer = (name: string) => db.insert(players).values({ name, nameNormalized: name.toLowerCase(), serverId: db.select().from(players).get()!.serverId }).returning().get().id;

test("a reading older than the stored one of the same kind does not replace it, one a few minutes apart does (clocks differ)", () => {
  const id = newPlayer("Lateself");
  upsertProfile(id, reading("self", 45), at("2026-12-20 18:00:00"));
  assert.deepEqual(storedOf(id), ["self", 45, "2026-12-20 18:00:00"], "it carries the age of the fight it was read in");
  upsertProfile(id, reading("self", 40), at("2026-12-20 17:40:00"));
  assert.deepEqual(storedOf(id), ["self", 45, "2026-12-20 18:00:00"], "twenty minutes older: an earlier fight that came late");
  upsertProfile(id, reading("self", 46), at("2026-12-20 17:50:00"));
  assert.deepEqual(storedOf(id), ["self", 46, "2026-12-20 18:00:00"], "ten minutes: another clock; the age never runs backwards");
  upsertProfile(id, reading("self", 47), at("2026-12-20 19:00:00"));
  assert.deepEqual(storedOf(id), ["self", 47, "2026-12-20 19:00:00"]);
});

test("a late reading of a better kind replaces a newer one: the own client's for a week, another player's for an hour", () => {
  const seen = newPlayer("Lateafterseen");
  upsertProfile(seen, reading("seen", 45), at("2026-12-20 18:00:00"));
  upsertProfile(seen, reading("self", 40), at("2026-12-12 18:00:00"));
  assert.deepEqual(storedOf(seen), ["seen", 45, "2026-12-20 18:00:00"], "eight days old: too old");
  upsertProfile(seen, reading("self", 44), at("2026-12-17 18:00:00"));
  assert.deepEqual(storedOf(seen), ["self", 44, "2026-12-17 18:00:00"], "three days old: his own client knows more, and it keeps its own age");

  const nc = newPlayer("Lateafternc");
  const page = { gear: [{ slot: 1, itemId: 110150026, enchant: 0 }], skills: [], boardCounts: [], daevanion: [], level: 45, classId: 1, titleId: null };
  upsertNcProfile(nc, page as never, at("2026-12-20 18:00:00"));
  upsertProfile(nc, reading("seen", 40), at("2026-12-20 16:30:00"));
  assert.deepEqual(storedOf(nc)[0], "nc", "the page is the newer one");
  upsertProfile(nc, reading("seen", 44), at("2026-12-20 17:10:00"));
  assert.deepEqual(storedOf(nc), ["seen", 44, "2026-12-20 17:10:00"], "less than an hour: the page may have been behind");
});

test("combat power and item level of a fight uploaded late do not replace newer ones", () => {
  const id = newPlayer("Latepower");
  const nc = () => db.select({ power: playerNcCharacter.combatPower, level: playerNcCharacter.itemLevel, at: playerNcCharacter.clientStatsAt }).from(playerNcCharacter).where(eq(playerNcCharacter.playerId, id)).get();
  db.insert(playerNcCharacter).values({ playerId: id, status: "ok", combatPower: 200_000, itemLevel: 100, fetchedAt: at("2026-12-20 12:00:00"), nextTryAt: 1 }).run();
  upsertProfile(id, { source: "self", level: 45, combatPower: 150_000, itemLevel: 90 }, at("2026-12-19 12:00:00"));
  assert.deepEqual(nc(), { power: 200_000, level: 100, at: null }, "read a day before NC's page");
  upsertProfile(id, { source: "self", level: 45, combatPower: 210_000, itemLevel: 101 }, at("2026-12-20 18:00:00"));
  assert.deepEqual(nc(), { power: 210_000, level: 101, at: at("2026-12-20 18:00:00") });
  upsertProfile(id, { source: "self", level: 45, combatPower: 205_000 }, at("2026-12-20 15:00:00"));
  assert.deepEqual(nc(), { power: 210_000, level: 101, at: at("2026-12-20 18:00:00") }, "read three hours before the client's own newer value");
});

test("a fight uploaded late: profile, legion, faction and last-seen time of newer uploads stay; a clock that runs ahead dates nothing into the future", () => {
  const fight = (start: string, end: string, extra: Record<string, unknown>) =>
    processUpload({ ...aion2Upload([participant("Lateling", { isSelf: true, serverId: 1304, ...extra })]), startedAt: start, endedAt: end });
  fight("2026-12-20T18:00:00.000Z", "2026-12-20T18:02:00.000Z", { guild: "Newlegion", faction: "Elyos", profile: reading("self", 45) });
  const row = () => db.select().from(players).where(eq(players.name, "Lateling")).get()!;
  assert.deepEqual([row().guild, row().lastSeenAt], ["Newlegion", "2026-12-20 18:02:00"]);
  fight("2026-12-10T18:00:00.000Z", "2026-12-10T18:02:00.000Z", { guild: "Oldlegion", faction: "Asmodian", profile: reading("self", 40) });
  assert.deepEqual([row().guild, row().faction, row().lastSeenAt], ["Newlegion", "Elyos", "2026-12-20 18:02:00"]);
  assert.deepEqual(storedOf(row().id), ["self", 45, "2026-12-20 18:02:00"]);
  db.update(players).set({ guild: null, faction: "" }).where(eq(players.id, row().id)).run();
  fight("2026-12-11T18:00:00.000Z", "2026-12-11T18:02:00.000Z", { guild: "Oldlegion", faction: "Elyos" });
  assert.deepEqual([row().guild, row().faction, row().lastSeenAt], ["Oldlegion", "Elyos", "2026-12-20 18:02:00"], "what nobody has said yet is still taken from it");
  fight("2126-12-21T18:00:00.000Z", "2126-12-21T18:02:00.000Z", { guild: "Nextlegion", faction: "Elyos", profile: reading("self", 46) });
  assert.equal(row().guild, "Nextlegion");
  assert.ok(at(row().lastSeenAt) <= Date.now() && at(storedOf(row().id)[2] as string) <= Date.now());
});

test("NC's page brings an own profile up to date piece by piece: what is the same keeps the details only the game knows", () => {
  const id = newPlayer("Piecewise");
  const t1 = at("2026-12-20 18:00:00");
  const t2 = at("2026-12-20 20:00:00");
  const skill = (sid: number, level: number, equipped = true) => ({ id: sid, level, baseLevel: level - 1, stigma: false, equipped });
  const presets = [
    { index: 1, active: true, seenAt: "2026-12-20T18:00:00.000Z", skills: [skill(11010000, 10), skill(11020000, 12), skill(11030000, 3, false)] },
    { index: 2, active: false, seenAt: "2026-12-18T18:00:00.000Z", skills: [skill(11010000, 14), skill(11020000, 5), skill(11030000, 3, false)] },
  ];
  upsertProfile(id, {
    source: "self", level: 44, classId: 1,
    gear: [
      { slot: 1, itemId: 110150026, enchant: 5, stones: [{ stat: 128, tier: 2 }], itemLevel: 58 },
      { slot: 2, itemId: 115040031, enchant: 0, stones: [{ stat: 199, tier: 2 }], itemLevel: 39 },
      { slot: 3, itemId: 110830047, enchant: 2, stones: [{ stat: 255, tier: 1 }] },
      { slot: 4, itemId: 110830048, enchant: 2 },
    ],
    skills: presets[0].skills, presets,
    daevanion: [{ board: 11, nodes: [1, 2, 3] }, { board: 12, nodes: [1, 2] }, { board: 13, nodes: [9] }, { board: 14, nodes: [1, 2] }],
    titles: [{ slot: 1, titleId: 13010021 }, { slot: 2, titleId: 13010025 }],
  } as never, t1);
  const row = () => db.select().from(playerProfiles).where(eq(playerProfiles.playerId, id)).get()!;
  const json = (text: string) => JSON.parse(text);
  const ncSkill = (sid: number, level: number) => ({ id: sid, level, baseLevel: level, stigma: false, equipped: true });
  const page = (skills: unknown[]) => ({
    level: 45, classId: 1, titleId: 11020044, skills,
    gear: [{ slot: 1, itemId: 110150026, enchant: 5 }, { slot: 2, itemId: 115040031, enchant: 3 }, { slot: 3, itemId: 110830099, enchant: 0 }],
    boardCounts: [{ board: 11, count: 2 }, { board: 12, count: 2 }, { board: 15, count: 1 }],
    daevanion: [{ board: 11, nodes: [3, 2, 1] }, { board: 12, nodes: [1, 2, 5] }, { board: 15, nodes: [1, 7] }],
  }) as never;
  const own = row();

  // levels the page shows belong to the second preset: that one is active now, both keep everything
  upsertNcProfile(id, page([ncSkill(11010000, 14), ncSkill(11020000, 5), ncSkill(11050000, 0)]), t2);
  assert.deepEqual(json(row().gearJson), [
    { slot: 1, itemId: 110150026, enchant: 5, stones: [{ stat: 128, tier: 2 }], itemLevel: 58 },
    { slot: 2, itemId: 115040031, enchant: 3, stones: [{ stat: 199, tier: 2 }] },
    { slot: 3, itemId: 110830099, enchant: 0 },
  ], "same piece: untouched; a higher enchant keeps the stones; another piece: the page's; a piece taken off is gone");
  assert.deepEqual(json(row().presetsJson).map((p: { active: boolean }) => p.active), [false, true]);
  assert.deepEqual(json(row().skillsJson), presets[1].skills);
  assert.deepEqual(json(row().daevanionJson), [
    { board: 11, nodes: [1, 2, 3] }, { board: 12, nodes: [1, 2, 5] }, { board: 13, nodes: [9] }, { board: 15, nodes: [1, 7] },
  ], "the same board stays as it is, a changed one is the page's, one with only its start node is not on the page, a reset one is gone");
  assert.deepEqual([row().level, row().source, row().updatedAt, row().titlesJson, row().ncAt], [45, "self", own.updatedAt, own.titlesJson, "2026-12-20 20:00:00"]);

  // levels no preset has: the active one takes them, the unused skill and the other preset stay
  // (level 0 on the page is a stigma he does not wear)
  upsertNcProfile(id, page([ncSkill(11010000, 15), ncSkill(11020000, 0), ncSkill(11040000, 1), ncSkill(11050000, 0)]), t2);
  const now = json(row().presetsJson);
  assert.deepEqual(now[1].skills.map((k: { id: number; level: number }) => [k.id, k.level]), [[11010000, 15], [11030000, 3], [11040000, 1]]);
  assert.deepEqual(now[0].skills, presets[0].skills);
  assert.deepEqual(json(row().skillsJson), now[1].skills);

  // the next reading of the own client is the newest again
  upsertProfile(id, { source: "self", level: 45, gear: [{ slot: 1, itemId: 110150026, enchant: 7 }] } as never, at("2026-12-20 21:00:00"));
  assert.deepEqual([row().ncAt, json(row().gearJson).length], [null, 1]);
});
