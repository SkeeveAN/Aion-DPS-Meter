using System.Buffers.Binary;
using System.IO;
using System.Text;
using System.Text.Json;
using AionDPS.Aion2;
using AionDPS.Aion2.Capture;
using AionDPS.Aion2.Protocol;
using AionDPS.Combat.Sources;
using AionDPS.Data;
using AionDPS.Upload;
using AionDPS.Ui;

namespace AionDPS.Combat;

/// <summary>
/// Self-checks for the combat-source seam and the Aion 2 machinery that can be verified without
/// a running game: TCP
/// reassembly must survive reordering and retransmission, and the data-driven decoder must turn a
/// synthetic protocol description into the right events. Run from SelfCheck.Run().
/// </summary>
public static class SelfCheckAion2
{
    public static bool Run()
    {
        bool ok = true;
        ok &= RunCombatSourceSeamScenario();
        ok &= RunTcpReassemblerScenario();
        ok &= RunTcpReassemblerPaddingScenario();
        ok &= RunGameFlowDetectorScenario();
        ok &= RunEffectAuraScenario();
        ok &= RunNetworkStatsScenario();
        ok &= RunAion2ProtocolScenario();
        ok &= RunAion2RealCaptureScenario();
        ok &= RunAion2BundleScenario();
        ok &= RunAion2NoDamageFrameScenario();
        ok &= RunAion2SummonOwnerScenario();
        ok &= RunAion2NamedSummonScenario();
        ok &= RunAion2WhoseObjectScenario();
        ok &= RunAion2RosterReplacesPartyScenario();
        ok &= RunAion2GuildScenario();
        ok &= RunAion2PartyByClassScenario();
        ok &= RunAion2LongNameScenario();
        ok &= RunAion2RosterCombatPowerScenario();
        ok &= RunAion2AccentAndLeftoverSummonScenario();
        ok &= RunAion2WindOnUnseenBossScenario();
        ok &= RunAion2RosterHomeServerScenario();
        ok &= RunAion2RosterBogusServerScenario();
        ok &= RunAion2RosterCharacterNumberScenario();
        ok &= RunAion2ViewedServerScenario();
        ok &= RunAion2SpiritBasicAttackScenario();
        ok &= RunAion2ShieldIsNoSummonScenario();
        ok &= RunAion2TwoSorcerersScenario();
        ok &= RunAion2DotTickScenario();
        ok &= RunAion2HitPointsScenario();
        ok &= RunHpCheckScenario();
        ok &= RunAion2BossSelfHealScenario();
        ok &= RunAion2DebuffHitsScenario();
        ok &= RunAion2SoloLocalNameScenario();
        ok &= RunAion2NamesScenario();
        ok &= RunAion2KillsAvoidsScenario();
        ok &= RunAion2MidStreamScenario();
        ok &= RunAion2CharacterScenario();
        ok &= RunAion2LoginListsScenario();
        ok &= RunAion2OwnProfileExtrasScenario();
        ok &= RunAion2ItemDetailsScenario();
        ok &= RunAion2ArcanaScenario();
        ok &= RunAion2PantheonScenario();
        ok &= RunAion2ActionBarScenario();
        ok &= RunAion2SpeciesScenario();
        ok &= RunAion2CharacterStoreScenario();
        ok &= RunAion2CharacterSwitchScenario();
        ok &= RunAion2PresetScenario();
        ok &= SelfCheckNextCharacter.Run();
        ok &= RunAion2SeenProfileScenario();
        ok &= RunRestartSnapshotScenario();
        ok &= RunAion2BossSpawnScenario();
        ok &= RunAion2SpawnHitPointsScenario();
        ok &= RunAion2BossRealMaxScenario();
        ok &= RunUploadSpawnMaxScenario();
        ok &= RunEqualizedArenaScenario();
        ok &= RunSeenStatsScenario();
        ok &= RunArenaRefillScenario();
        ok &= RunArenaUploadNamesScenario();
        ok &= RunClassCatalogScenario();
        ok &= RunTimeTextScenario();
        ok &= RunSkillNameLanguageScenario();
        ok &= RunSettingsMigrationScenario();
        ok &= RunHotkeyBindingScenario();
        return ok;
    }

    private static bool RunCombatSourceSeamScenario()
    {
        Console.WriteLine("[selftest] Combat-source seam (FakeCombatSource):");
        var fake = new FakeCombatSource();
        int you = fake.Entities.LocalPlayerId;
        fake.Enqueue(new DamageEvent(DateTime.UtcNow, you, fake.IdOf("Dummy"), 10, IsHeal: false));
        bool fakePausedDiscards = fake.Poll(true).IsEmpty && fake.Poll(false).IsEmpty;
        fake.Enqueue(new DamageEvent(DateTime.UtcNow, you, fake.IdOf("Dummy"), 10, IsHeal: false));
        bool fakeDelivers = fake.Poll(false).Damage.Count == 1 && fake.Entities.IsLocalPlayer(you);
        Console.WriteLine($"  -> FakeCombatSource honours pause and delivers queued batches: {fakePausedDiscards && fakeDelivers}");
        return fakePausedDiscards && fakeDelivers;
    }

    private static readonly FrameLayout TestLayout = new(LengthOffset: 0, LengthSize: 2, LittleEndian: true, LengthIncludesHeader: true, HeaderSize: 4, OpcodeOffset: 2, OpcodeSize: 2, MaxFrameLength: 4096);

    private static byte[] Frame(ushort opcode, params byte[] body)
    {
        var frame = new byte[4 + body.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(frame, (ushort)frame.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(frame.AsSpan(2), opcode);
        body.CopyTo(frame, 4);
        return frame;
    }

    private static TcpSegment Segment(uint seq, byte[] bytes) =>
        new(new DateTime(2026, 9, 22, 20, 0, 0, DateTimeKind.Utc), "10.0.0.1:7777", "192.168.0.2:50000", seq, bytes, FromServer: true);

    /// <summary>
    /// Real frames from the 2026-09-30 EU capture (game server port 13328), each annotated with what
    /// the in-game combat log showed for that hit. Goes through the shipped opcodes.json, the
    /// varint framing and the real decoder - the regression test for the calibration.
    /// </summary>
    private static bool RunAion2RealCaptureScenario()
    {
        Console.WriteLine("[selftest] Aion 2 real capture (varint framing + damage frame, shipped opcodes.json):");
        // (frame body incl. opcode, expected amount, expected crit, expected heal, expected skill)
        (string Hex, long Amount, bool Crit, bool Heal, string Skill)[] frames =
        {
            ("04388484030600be08fe26a8004f02000002433baf4101000000ba4ffd020100", 381, false, false, "Keen Strike"),
            ("04388484032600be08fe26a8005703000002433baf4101000000ba4fcc0401020100", 588, true, false, "Keen Strike"),
            ("04388484032600be080e4ea8004b02000002837dbe4101000000ba4fb00301010100", 432, false, false, "Rupture Strike"),
            ("0438be080400be0857fcb2004a020792ea4501000000ba4f410100", 65, false, true, "Blood Absorption"),
        };

        var wire = new List<byte>();
        foreach (var f in frames)
        {
            byte[] body = Convert.FromHexString(f.Hex);
            // Record = LEB128(length) + body, where length = body.Length + 4 (total = length + prefix - 4).
            int length = body.Length + 4;
            while (length >= 0x80)
            {
                wire.Add((byte)(length & 0x7f | 0x80));
                length >>= 7;
            }

            wire.Add((byte)length);
            wire.AddRange(body);
        }

        Aion2Protocol protocol = Aion2Protocol.Load();
        using var source = new Aion2PacketCombatSource(protocol);
        source.Ingest(Segment(1000, wire.ToArray()));
        CombatBatch batch = source.Poll(false);

        bool calibrated = protocol.IsCalibrated && protocol.ServerPorts.Contains(13328);
        bool count = batch.Damage.Count == frames.Length;
        bool all = count;
        for (int i = 0; count && i < frames.Length; i++)
        {
            DamageEvent ev = batch.Damage[i];
            bool match = ev.Amount == frames[i].Amount && ev.IsCritical == frames[i].Crit && ev.IsHeal == frames[i].Heal && ev.Skill == frames[i].Skill;
            Console.WriteLine($"  -> frame {i}: {ev.Skill} {ev.Amount}{(ev.IsCritical ? " crit" : "")}{(ev.IsHeal ? " heal" : "")} (expected {frames[i].Skill} {frames[i].Amount}): {match}");
            all &= match;
        }

        bool classNamed = count && source.Entities.NameFor(batch.Damage[0].SourceObjectId) is string name && name.StartsWith("Player #", StringComparison.Ordinal)
            && source.Entities is Aion2EntityDirectory dir && dir.ClassOf(batch.Damage[0].SourceObjectId) == "Gladiator";
        Console.WriteLine($"  -> calibrated, port 13328 known: {calibrated}; {frames.Length} frames decoded: {count}");
        Console.WriteLine($"  -> an unnamed player is shown as \"Player #id\" (the class is the icon's job) and its class is Gladiator: {classNamed}");
        return calibrated && all && classNamed;
    }

    /// <summary>A real bundle frame (opcode 0xFFFF, LZ4 block) from the same capture: twenty inner
    /// frames of which ten use the damage opcode and four are real hits (the other six are the
    /// no-damage companion frames, see <see cref="RunAion2NoDamageFrameScenario"/>). Before bundles
    /// were unpacked those hits were silently missing - roughly 40 % of all damage frames in a real
    /// session.</summary>
    private static bool RunAion2BundleScenario()
    {
        Console.WriteLine("[selftest] Aion 2 bundle frame (LZ4) from a real capture:");
        const string bundleHex = "ffff08020000ff13200438b81c0400ec1b5e7d14011a02c3f8006c01000000c24e87080100200438f81b1d000150c40701001e1d0015003a0015c43a000c1b002700c51b004f200438ea53000212cd53001fea530007071b000c53001fe153000212b353001fe1530007071b00095300f100332a38f81b011335ade5cc0ae02e0001006065a020f4a0019e00f0090c5e7d1401004f576fc60aa7724600c021440d0e92f81b012e0090160538f81b09ec1b354a0120c00b2a0080332a38ea1b0113391f000f4d001415ea4d0010ea4d0010394d00118d77004f332a38e19a001c15e14d0010e14d00019a0011854d00b00e0036857120f4a0010000";
        long[] expected = { 1031, 964, 973, 947 };

        // LZ4 sanity: a literal-only block round-trips, a bad back-reference is rejected.
        bool lz4Literal = Aion2Lz4.TryDecompress(new byte[] { 0x30, 1, 2, 3 }, 3, out byte[] lit) && lit.SequenceEqual(new byte[] { 1, 2, 3 });
        bool lz4Rejects = !Aion2Lz4.TryDecompress(new byte[] { 0x11, 9, 0x05, 0x00 }, 10, out _);

        byte[] body = Convert.FromHexString(bundleHex);
        var wire = new List<byte>();
        int length = body.Length + 4;
        while (length >= 0x80)
        {
            wire.Add((byte)(length & 0x7f | 0x80));
            length >>= 7;
        }

        wire.Add((byte)length);
        wire.AddRange(body);

        Aion2Protocol protocol = Aion2Protocol.Load();
        using var source = new Aion2PacketCombatSource(protocol);
        source.Ingest(Segment(9000, wire.ToArray()));
        CombatBatch batch = source.Poll(false);

        bool bundleKnown = protocol.BundleOpcode == 0xFFFF;
        bool amounts = batch.Damage.Select(e => e.Amount).SequenceEqual(expected);
        bool oneActor = batch.Damage.Select(e => e.SourceObjectId).Distinct().Count() == 1;
        Console.WriteLine($"  -> LZ4 literal block decodes / bad back-reference is rejected: {lz4Literal && lz4Rejects}");
        Console.WriteLine($"  -> shipped opcodes.json names the bundle opcode: {bundleKnown}");
        Console.WriteLine($"  -> all {expected.Length} damage frames inside the bundle are decoded with their real amounts: {amounts}");
        Console.WriteLine($"  -> they belong to one actor: {oneActor}");
        return lz4Literal && lz4Rejects && bundleKnown && amounts && oneActor;
    }

    /// <summary>
    /// Damage-opcode frames whose first flag byte lacks bit 0x04 carry no damage block - only a 1-4
    /// "amount" that is really a counter. Real frames from a Krao Cave capture (2026-10-02, Ultimate
    /// Berk, a Spiritmaster): each real hit is followed by one or two such frames, and counting them
    /// doubled the hit counts (Combustion 68 instead of the 35 the in-game combat analyzer showed,
    /// Elemental Fusion 8 instead of 4) and diluted every crit rate.
    /// </summary>
    private static bool RunAion2NoDamageFrameScenario()
    {
        Console.WriteLine("[selftest] Aion 2 damage-opcode frames without a damage block (real Krao Cave frames):");
        (string Hex, long? Amount, bool Crit, string Skill)[] frames =
        {
            ("0438E1AD010600C522E0B7F80011020000028BD3276101000000A85ADA3E0100", 8026, false, "Elemental Fusion"),
            ("0438C5220000C522E2B7F8000F0253D4276101000000A85A0100", null, false, "Elemental Fusion"),
            ("0438C5220000C522E0B7F800110295D3276102000000A85A0200", null, false, "Elemental Fusion"),
            ("0438A5C7012600C522102DF90036030000014B9A556101000000A85A8D1701A7020100", 2957, true, "Dimensional Control"),
            ("0438E1AD010000C522102DF90014024C9A556101000000A85A0100", null, false, "Dimensional Control"),
            ("0438A9A6010400C522E046F6009D038BAF336001000000A85AA50F0100", 1957, true, "Jointstrike: Curse"),
            ("0438A9A6010000C522E046F6009D028DAF336001000000A85A0100", null, false, "Jointstrike: Curse"),
            ("0438A9A6010000C52240C0F40072020D199B5F01000000A85A0100", null, false, "Combustion"),
            ("043885AE010400D92440C0F40009020B199B5F010000009656E7040100", 615, false, "Combustion"),
        };

        var wire = new List<byte>();
        foreach (var f in frames)
        {
            byte[] body = Convert.FromHexString(f.Hex);
            int length = body.Length + 4;
            while (length >= 0x80)
            {
                wire.Add((byte)(length & 0x7f | 0x80));
                length >>= 7;
            }

            wire.Add((byte)length);
            wire.AddRange(body);
        }

        using var source = new Aion2PacketCombatSource(Aion2Protocol.Load());
        source.Ingest(Segment(5000, wire.ToArray()));
        CombatBatch batch = source.Poll(false);

        var hits = frames.Where(f => f.Amount is not null).ToList();
        bool onlyHits = batch.Damage.Count == hits.Count;
        bool all = onlyHits;
        for (int i = 0; onlyHits && i < hits.Count; i++)
        {
            DamageEvent ev = batch.Damage[i];
            bool match = ev.Amount == hits[i].Amount && ev.IsCritical == hits[i].Crit && ev.Skill == hits[i].Skill && !ev.IsHeal;
            Console.WriteLine($"  -> hit {i}: {ev.Skill} {ev.Amount}{(ev.IsCritical ? " crit" : "")} (expected {hits[i].Skill} {hits[i].Amount}): {match}");
            all &= match;
        }

        Console.WriteLine($"  -> {frames.Length} frames, only the {hits.Count} with a damage block become hits ({batch.Damage.Count}): {onlyHits}");
        return all;
    }

    /// <summary>
    /// Summoned spirits get a new entity id at every summon; their spawn frame names the summoner.
    /// Real frames from a Canyon Urugugu capture (2026-10-02, Divine Auldor) with three
    /// Spiritmasters in the party: a Water Spirit of Destinyy (id 10894) and a Fire Spirit of the
    /// local player (id 3279). Their hits must land on their summoners - the in-game combat analyzer
    /// lists them under the player, and with this the local player's 320 hits / 48 % crit / per-skill
    /// totals on Auldor match it exactly. A monster is nobody's summon, which also clears a summon
    /// whose id the server hands out again.
    /// </summary>
    private static bool RunAion2SummonOwnerScenario()
    {
        Console.WriteLine("[selftest] Aion 2 summoned spirits credited to their summoner (real Canyon Urugugu frames):");
        const string waterSpiritSpawn = "4136A5AE011F1000C18E2C0000020028A04500788245008031440E86B1437AFC01DF28DF2819070000190700000000000000000000000000005892010064000000F04902000100000000000000A08601000000000090D00300010111010F329A09FFFFFFFFFFFFFFFF8075D52ABB0300008E5509022B5A9B45CADA7B4590C525440702068E2A000002CD00C4040000D0003D0100001E000000E31D030000";
        const string fireSpiritSpawn = "4136B7DD011F1000B28E2C00400200E8E44500F06B4500806C443AAF7D4366B40198639863630B0000630B000000000000000000000000000060B2010064000000F04902000100000000000000A08601000000000000E20400010101110144AA9809FFFFFFFFFFFFFFFF8075D52ABB030000CF190E02FB71E7451296784571BE6044070206CF0C000002CD005A000000D000300100002D000000DD1D030000";
        const string waterSpiritHit = "0438EC91010600A5AE01BB86010002020000024FA09800010000009E5A690100";
        const string waterSpiritSpawnHeal = "0438A5AE010400A5AE01343F030101025CB04465010000009E5AB0DB060100";
        const string fireSpiritCrit = "0438EC91012600B7DD01AE8601000503000002D99A980001000000C0528B0501410100";
        // The same id handed out again, to a monster (NPC 2356702, a Whispering Water Elemental): somebody else's effect on it makes it nobody's summon.
        string reusedAsMonster = waterSpiritSpawn.Replace("C18E2C00", "DEF52300", StringComparison.Ordinal);

        static byte[] Wire(params string[] hexes)
        {
            var wire = new List<byte>();
            foreach (string hex in hexes)
            {
                byte[] body = Convert.FromHexString(hex);
                int length = body.Length + 4;
                while (length >= 0x80)
                {
                    wire.Add((byte)(length & 0x7f | 0x80));
                    length >>= 7;
                }

                wire.Add((byte)length);
                wire.AddRange(body);
            }

            return wire.ToArray();
        }

        using var source = new Aion2PacketCombatSource(Aion2Protocol.Load());
        var dir = (Aion2EntityDirectory)source.Entities;
        byte[] first = Wire(waterSpiritSpawn, fireSpiritSpawn, waterSpiritHit, waterSpiritSpawnHeal, fireSpiritCrit);
        source.Ingest(Segment(7000, first));
        CombatBatch batch = source.Poll(false);

        bool owners = dir.SummonOwnerOf(22309) == 10894 && dir.SummonOwnerOf(28343) == 3279;
        bool waterToDestinyy = batch.Damage.Count == 2 && batch.Damage[0].SourceObjectId == 10894 && batch.Damage[0].Amount == 105 && !batch.Damage[0].IsHeal;
        bool spawnHealDropped = batch.Damage.Count == 2 && !batch.Damage.Any(d => d.IsHeal);
        bool fireToLocal = batch.Damage.Count == 2 && batch.Damage[1].SourceObjectId == 3279 && batch.Damage[1].Amount == 651 && batch.Damage[1].IsCritical;

        byte[] second = Wire(reusedAsMonster, waterSpiritHit);
        source.Ingest(Segment(7000 + (uint)first.Length, second));
        CombatBatch after = source.Poll(false);
        bool reuseCleared = dir.SummonOwnerOf(22309) is null && after.Damage.Count == 1 && after.Damage[0].SourceObjectId == 22309;

        // And once more to a spirit: the blow the monster struck under that id stays the monster's (Deus Research Base, 2026-12-18: half an hour later it became a stranger's).
        dir.DrainResolvedOwners();
        source.Ingest(Segment(7000 + (uint)first.Length + (uint)second.Length, Wire(waterSpiritSpawn)));
        source.Poll(false);
        bool monsterKeepsItsBlow = dir.SummonOwnerOf(22309) == 10894 && dir.DrainResolvedOwners().Count == 0;

        Console.WriteLine($"  -> spawn frames name the summoners (Destinyy 10894, local 3279): {owners}");
        Console.WriteLine($"  -> the Water Spirit's 105 is credited to Destinyy: {waterToDestinyy}");
        Console.WriteLine($"  -> the spirit's own spawn heal is no heal of its summoner's: {spawnHealDropped}");
        Console.WriteLine($"  -> the Fire Spirit's 651 crit is credited to the local player: {fireToLocal}");
        Console.WriteLine($"  -> the id respawning as a monster is no longer anybody's summon: {reuseCleared}");
        Console.WriteLine($"  -> the monster keeps its blow when a spirit gets its id: {monsterKeepsItsBlow}");
        return owners && waterToDestinyy && spawnHealDropped && fireToLocal && reuseCleared && monsterKeepsItsBlow;
    }

    /// <summary>
    /// Damage-over-time ticks (opcode 0x0538), real frames from the Krao Cave capture (2026-10-02,
    /// Ultimate Berk). Without them the local player's Jointstrike: Curse read 9,367 (its direct
    /// hits only) against the in-game analyzer's 21,547; its 23 ticks add exactly the missing
    /// 12,180. Only ticks with a damage amount and a skill id, dealt to someone else, count.
    /// </summary>
    private static bool RunAion2DotTickScenario()
    {
        Console.WriteLine("[selftest] Aion 2 damage-over-time ticks (real Krao Cave frames):");
        (string Hex, long? Amount, int Actor, int Target, string? Skill)[] frames =
        {
            ("0538D490020AC522108BAF3360A804E046F600", 552, 4421, 34900, "Jointstrike: Curse"),
            ("0538D490020AD924248BAF3360C901E046F600", 201, 4697, 34900, "Jointstrike: Curse"),
            ("0538C5220AD49002F402E71327076AE0771B00", 106, 34900, 4421, null),
            // A player's tick on itself (flags 0x0B: damage, heal and skill fields) - not damage dealt.
            ("0538833A0B833A91015FB2FC0BFF03AA01DDAF1E00", null, 0, 0, null),
            // Heal-only (0x09) and no-amount (0x08) ticks.
            ("0538D92409833A240BED006CBA02407D1401", null, 0, 0, null),
            // A Chanter's Recuperation on a party member: the same 0x0a shape as a damage tick, but
            // a heal - once counted as damage, it made the whole party read as enemies.
            ("0538D9240A833A490BED006C4D407D1401", null, 0, 0, null),
            // The same Recuperation as a direct hit on a member the meter has not seen cast yet.
            ("0438D9240400833A407D140105020BED006C010000008256B4020100", null, 0, 0, null),
            ("0538C52208C522EC0195D32761E2B7F800", null, 0, 0, null),
        };

        var wire = new List<byte>();
        foreach (var f in frames)
        {
            byte[] body = Convert.FromHexString(f.Hex);
            int length = body.Length + 4;
            while (length >= 0x80)
            {
                wire.Add((byte)(length & 0x7f | 0x80));
                length >>= 7;
            }

            wire.Add((byte)length);
            wire.AddRange(body);
        }

        using var source = new Aion2PacketCombatSource(Aion2Protocol.Load());
        source.Ingest(Segment(6000, wire.ToArray()));
        CombatBatch batch = source.Poll(false);

        var ticks = frames.Where(f => f.Amount is not null).ToList();
        bool recuperationIsHeal = batch.Damage.Count(e => e.IsHeal && !e.IsTick && e.Skill == "Recuperation" && e.Amount == 308) == 1;
        batch = batch with { Damage = batch.Damage.Where(e => !e.IsHeal).ToList() };
        bool onlyTicks = batch.Damage.Count == ticks.Count;
        bool all = onlyTicks;
        for (int i = 0; onlyTicks && i < ticks.Count; i++)
        {
            DamageEvent ev = batch.Damage[i];
            bool match = ev.Amount == ticks[i].Amount && ev.SourceObjectId == ticks[i].Actor && ev.TargetObjectId == ticks[i].Target && !ev.IsHeal && ev.IsTick
                && (ticks[i].Skill is null || ev.Skill == ticks[i].Skill);
            Console.WriteLine($"  -> tick {i}: {ev.SourceObjectId} -> {ev.TargetObjectId} {ev.Skill} {ev.Amount} (expected {ticks[i].Actor} -> {ticks[i].Target} {ticks[i].Amount}): {match}");
            all &= match;
        }

        // Jointstrike: Curse on Ultimate Berk as the in-game analyzer lists it: 6 hits, 21,547 damage
        // (here: two casts and three ticks) - the ticks raise the total, not the hit count.
        DateTime at = new(2026, 10, 2, 11, 52, 4);
        var curse = new List<DamageEvent>
        {
            new(at, 4421, 34900, 1739, false, "Jointstrike: Curse", IsCritical: true),
            new(at.AddSeconds(10), 4421, 34900, 1957, false, "Jointstrike: Curse"),
            new(at.AddSeconds(1), 4421, 34900, 552, false, "Jointstrike: Curse", IsTick: true),
            new(at.AddSeconds(2), 4421, 34900, 552, false, "Jointstrike: Curse", IsTick: true),
            new(at.AddSeconds(11), 4421, 34900, 528, false, "Jointstrike: Curse", IsTick: true),
        };
        SkillUsage usage = SkillBreakdown.For(curse).Single();
        bool ticksNotHits = usage.Hits == 2 && usage.CritHits == 1 && usage.Total == 1739 + 1957 + 552 + 552 + 528 && usage.Min == 1739 && usage.Max == 1957;

        Console.WriteLine($"  -> {frames.Length} tick frames, only the {ticks.Count} damage ticks dealt to another entity count ({batch.Damage.Count}): {onlyTicks}");
        Console.WriteLine($"  -> in the skill breakdown ticks add to the total but not to hits/crits/min/max: {ticksNotHits}");
        Console.WriteLine($"  -> a Recuperation hit on a member not yet seen casting is a heal, not damage: {recuperationIsHeal}");

        // Recuperation's own ticks, rebuilt from the values logged on the Krao Cave capture: announced 334 (0x09), then 83 per tick (0x0b) while
        // the amount field counts down what is left - each tick is a heal of 83.
        string[] hot =
        {
            "0538862D09833A240BED006CCE02407D1401",
            "0538862D0B833A240BED006CFB0153407D1401",
            "0538862D0B833A240BED006CA80153407D1401",
        };
        var hotWire = new List<byte>();
        foreach (string hex in hot)
        {
            byte[] body = Convert.FromHexString(hex);
            hotWire.Add((byte)(body.Length + 4));
            hotWire.AddRange(body);
        }

        using var hotSource = new Aion2PacketCombatSource(Aion2Protocol.Load());
        hotSource.Ingest(Segment(8000, hotWire.ToArray()));
        var hotEvents = hotSource.Poll(false).Damage;
        bool hotTicks = hotEvents.Count == 2 && hotEvents.All(e => e.IsHeal && e.IsTick && e.Amount == 83 && e.Skill == "Recuperation");
        Console.WriteLine($"  -> Recuperation's ticks are heals of 83 each, the announcement is no heal: {hotTicks}");
        // Nayatman's helper mends him (2026-12-30 17:38:12): 3,349,995 announced, then five ticks of 669,999, the last one in the shape of a damage tick.
        // The boss's hit points went down by that much less than the group hit; read as damage, the ticks put 7,369,989 on him.
        string[] mend =
        {
            "053888EB05098A8406AC0113A04607EBBBCC0128CF1200",
            "053888EB050B8A8406AC0113A04607BCC9A301AFF22828CF1200",
            "053888EB050B8A8406AC0113A046078DD77AAFF22828CF1200",
            "053888EB050B8A8406AC0113A04607DEE451AFF22828CF1200",
            "053888EB050B8A8406AC0113A04607AFF228AFF22828CF1200",
            "053888EB050A8A8406AC0113A04607AFF22828CF1200",
        };
        // Wave Armor throws a monster's blow back (flags 0x4a): the skill that set it off stands between the amount and the skill.
        const string thrownBack = "053891AF054AFC108701EC560244F6022CD51200781AAE00";
        var mendWire = new List<byte>();
        foreach (string hex in mend.Append(thrownBack))
        {
            byte[] body = Convert.FromHexString(hex);
            mendWire.Add((byte)(body.Length + 4));
            mendWire.AddRange(body);
        }

        using var mendSource = new Aion2PacketCombatSource(Aion2Protocol.Load());
        mendSource.Ingest(Segment(9000, mendWire.ToArray()));
        var mendEvents = mendSource.Poll(false).Damage;
        var mended = mendEvents.Where(e => e.TargetObjectId == 95624).ToList();
        bool mends = mended.Count == 5 && mended.All(e => e.IsHeal && e.IsTick && e.SourceObjectId == 95624 && e.Amount == 669_999);
        var back = mendEvents.Where(e => e.TargetObjectId != 95624).ToList();
        bool reflected = back.Count == 1 && !back[0].IsHeal && back[0].IsTick && back[0].Amount == 374 && back[0].SourceObjectId == 2172 && back[0].Skill == "Wave Armor";
        // Two more heals in the shape of a blow. Necromancer Duanka's helper (2026-12-21 17:45:29): one hit frame of 1,140,480, 5 % of his hit points - the
        // game's table says HpHealRatio. Thamon (2026-12-16 20:44): in his phase every hit heals him by four times as much, also a hit of a player's
        // equipment (100014), which has no class; what a player's own effect does to him stays damage.
        var healDirectory = new Aion2EntityDirectory();
        healDirectory.NoteClass(158774, "Spiritmaster");
        healDirectory.SetSummonOwner(158773, 158774); // the spirit strikes, its owner wears the equipment
        var healDecoder = new Aion2FrameDecoder(Aion2Protocol.Load(), healDirectory);
        DamageEvent[] Decoded(string hex) => healDecoder.Decode(Convert.FromHexString(hex), new DateTime(2026, 12, 21, 17, 45, 29, DateTimeKind.Local)).ToArray();
        bool direct = Decoded("0438B6A50D0400B1E8057185180009023020940901000000904E80CE450100") is [{ IsHeal: true, Amount: 1_140_480, SourceObjectId: 217782, TargetObjectId: 217782 }];
        bool phase = Decoded("053892E1040AB5D8092543889009A475AE860100") is [{ IsHeal: true, Amount: 15_012, SourceObjectId: 77970, TargetObjectId: 77970 }]
            && Decoded("053892E1040AB5D80925039C9800A475AE860100") is [{ IsHeal: false, Amount: 15_012, SourceObjectId: 158774 }];
        mends &= direct && phase;
        Console.WriteLine($"  -> a boss's heal in one hit frame (Duanka, 1,140,480): {direct}; Thamon's heal set off by a player's equipment: {phase}");
        Console.WriteLine($"  -> a helper mending its boss is a heal of 669,999 five times, never damage: {mends}");
        Console.WriteLine($"  -> the blow Wave Armor throws back counts, 374: {reflected}");
        return all && ticksNotHits && recuperationIsHeal && hotTicks && mends && reflected;
    }

    /// <summary>
    /// The hit-point frame (0x008d), real frames from the solo Krao Cave run with a wipe (2026-10-02):
    /// Ultimate Berk worn down to 98,804, back to 123,000 under the same entity id for the retry,
    /// then hit again. Also a player's frame that mixes 4-byte stats with the 8-byte hit points, and
    /// a stats-only frame that carries no hit points at all.
    /// </summary>
    private static bool RunAion2HitPointsScenario()
    {
        Console.WriteLine("[selftest] Aion 2 hit points and boss reset (real Krao Cave frames):");
        DateTime t = new(2026, 10, 2, 12, 48, 45, DateTimeKind.Local);
        (double Seconds, string Hex)[] frames =
        {
            (0.0, "008DCE8D0102010008DD010000000000"),   // Berk 122,120
            (34.2, "008DCE8D01020100F481010000000000"),  // Berk 98,804 - the failed attempt ends
            (34.8, "008DCE8D0102010078E0010000000000"),  // Berk 123,000 - reset for the retry
            (56.8, "008DCE8D0102010093DD010000000000"),  // Berk 122,259
            (57.0, "008DCF19030201900A000003D89E01000100BD24000000000000"), // player 3279: 9,405 among 4-byte stats
            (57.1, "008DCF19030508CD0700000A60B201000BF04902000CA08601000D00E2040001075B1B000000000000"), // no current HP
        };

        using var source = new Aion2PacketCombatSource(Aion2Protocol.Load());
        var dir = (Aion2EntityDirectory)source.Entities;
        uint seq = 4000;
        foreach (var (seconds, hex) in frames)
        {
            byte[] body = Convert.FromHexString(hex);
            byte[] record = new byte[body.Length + 1];
            record[0] = (byte)(body.Length + 4);
            body.CopyTo(record, 1);
            source.Ingest(new TcpSegment(t.AddSeconds(seconds), "10.0.0.1:7777", "192.168.0.2:50000", seq, record, FromServer: true));
            seq += (uint)record.Length;
        }

        const int Berk = 18126;
        var berk = dir.HitPoints.SamplesAround(Berk, t, t.AddMinutes(1));
        bool readings = berk.Select(s => s.Hp).SequenceEqual(new long[] { 122_120, 98_804, 123_000, 122_259 });
        bool maximum = dir.HitPoints.HighestSeen(Berk) == 123_000;
        bool oneReset = dir.HitPoints.ResetsOf(Berk) is [var reset] && reset == t.AddSeconds(34.8);
        var player = dir.HitPoints.SamplesAround(3279, t, t.AddMinutes(1));
        bool playerHp = player.Count == 1 && player[0].Hp == 9_405;

        // A pull broken off at once (Afflicted Bakarma, 2026-12-21 20:07): 97 % left, out of combat, full again. The same rise without leaving combat is a heal.
        DateTime[] ResetsOfShortPull(bool leaves)
        {
            var pulled = new Aion2EntityDirectory();
            var decoder = new Aion2FrameDecoder(Aion2Protocol.Load(), pulled);
            foreach (var (seconds, hex) in new (double, string)[]
                     {
                         (-14.65, "008DD8F40102010040E7970400000000"), // 77,064,000: full
                         (-13.9, "218DD8F4010101A40C049AA2010000"),    // into combat
                         (-0.1, "008DD8F401020100F3CE780400000000"),   // 75,026,163
                         (0, leaves ? "218DD8F4010000" : ""),          // out of combat
                         (0, "008DD8F40102010059A0780400000000"),      // the last blow is still told after it
                         (0.05, "008DD8F40102010040E7970400000000"),   // full
                         (0.1, "008DD8F40102010011DC970400000000"),    // a straggler takes 2,863 off the full boss (as on 2026-12-18 22:47:16)
                         (26.1, "218DD8F4010101E5A8049AA2010000"),     // the real pull
                         (26.2, "008DD8F401020100BEBE970400000000"),
                     })
            {
                if (hex.Length > 0)
                {
                    decoder.Decode(Convert.FromHexString(hex), t.AddSeconds(100 + seconds));
                }
            }

            return pulled.HitPoints.ResetsOf(31320).ToArray();
        }

        bool shortPull = ResetsOfShortPull(leaves: true) is [var again] && again == t.AddSeconds(125.1) && ResetsOfShortPull(leaves: false).Length == 0;
        Console.WriteLine($"  -> Berk's readings 122,120 / 98,804 / 123,000 / 122,259: {readings}");
        Console.WriteLine($"  -> highest seen = its full health, 123,000: {maximum}");
        Console.WriteLine($"  -> exactly one reset, when it came back to full for the retry: {oneReset}");
        Console.WriteLine($"  -> a player's hit points behind 4-byte stats (9,405), a stats-only frame adds nothing: {playerHp}");
        // The same id again after a kill: the first reading comes with the first blow, so the new run begins with it, not after it.
        var respawned = new Aion2HitPoints();
        foreach (var (seconds, hp) in new[] { (0, 1_000L), (10, 0L), (60, 1_000L) })
        {
            respawned.Note(1, t.AddSeconds(seconds), hp);
            respawned.NoteCombat(1, inCombat: hp > 0, t.AddSeconds(seconds));
        }

        shortPull &= respawned.ResetsOf(1) is [var born] && born == t.AddSeconds(60);

        // The full reading that comes in the instant of a wipe's last blow is the reset, not hit points the boss had back in the run.
        var wipe = Combat.HpCheck.Evaluate(new[] { (t, 1_000L), (t.AddSeconds(1), 900L), (t.AddSeconds(2), 700L), (t.AddSeconds(2), 1_000L) },
            new[] { new DamageEvent(t, 2, 1, 50, false, "Strike"), new DamageEvent(t.AddSeconds(1), 2, 1, 100, false, "Strike"), new DamageEvent(t.AddSeconds(2), 2, 1, 200, false, "Strike") }, 1_000);
        shortPull &= wipe is { Lost: 300, Counted: 300, Killed: false };
        var straggler = Combat.HpCheck.Evaluate(new[] { (t, 1_000L), (t.AddSeconds(1), 900L), (t.AddSeconds(2), 700L), (t.AddSeconds(2.05), 1_000L), (t.AddSeconds(4), 990L) },
            new[] { new DamageEvent(t.AddSeconds(1), 2, 1, 100, false, "Strike"), new DamageEvent(t.AddSeconds(2), 2, 1, 200, false, "Strike"), new DamageEvent(t.AddSeconds(4), 2, 1, 10, false, "Strike") }, 1_000);
        shortPull &= straggler is { Lost: 200, Counted: 200, Killed: false };
        Console.WriteLine($"  -> a pull broken off at 97 % is a reset when the boss left combat, and only then: {shortPull}");
        return readings && maximum && oneReset && playerHp && shortPull;
    }

    /// <summary>
    /// The guard against wrong totals, on Ultimate Berk's real hit points from the solo Krao Cave
    /// retry (2026-10-02): 122,259 -> 103,698 -> 0. Hits that add up to what it lost match; the same
    /// hits counted twice, or a missing hit, are called out; and both attempts summed together (the
    /// old merge) are flagged as more damage than the boss has hit points.
    /// </summary>
    private static bool RunHpCheckScenario()
    {
        Console.WriteLine("[selftest] HP check (counted damage against hit points lost, real Berk readings):");
        const int Berk = 18126, You = 11707;
        DateTime t = new(2026, 10, 2, 12, 49, 42, 518, DateTimeKind.Local);
        var readings = new List<(DateTime, long)> { (t, 122_259), (t.AddSeconds(2.2), 103_698), (t.AddSeconds(15), 0) };
        var hits = new List<DamageEvent>
        {
            new(t, You, Berk, 741, false),                  // already in the first reading
            new(t.AddSeconds(1), You, Berk, 12_487, false),
            new(t.AddSeconds(2.2), You, Berk, 6_074, false), // same packet as the second reading
            new(t.AddSeconds(15), You, Berk, 108_000, false), // the killing blow, overkill included
        };

        HpCheckResult? match = HpCheck.Evaluate(readings, hits, 123_000);
        HpCheckResult? doubled = HpCheck.Evaluate(readings, hits.Append(hits[1]).ToList(), 123_000);
        HpCheckResult? missing = HpCheck.Evaluate(readings, hits.Where((_, i) => i != 1).ToList(), 123_000);
        var merged = hits.Prepend(new DamageEvent(t.AddSeconds(-50), You, Berk, 24_196, false)).ToList();
        HpCheckResult? overFull = HpCheck.Evaluate(readings, merged, 123_000);

        bool matchOk = match is { Verdict: HpCheckVerdict.Match, Lost: 18_561, Counted: 18_561, Killed: true, OverFullHealth: false };
        bool doubledOk = doubled is { Verdict: HpCheckVerdict.Excess };
        bool missingOk = missing is { Verdict: HpCheckVerdict.Missing };
        bool overFullOk = overFull is { OverFullHealth: true };
        bool noReadings = HpCheck.Evaluate(new List<(DateTime, long)>(), hits, 0) is null;

        // A shield phase (Transcendent Bakarma, 2026-10-02 23:09): no reading for 15 s, 976 HP
        // lost while 252,502 damage was shown - the game counts it, the check sets it aside.
        var phaseReadings = new List<(DateTime, long)> { (t, 1_000_000), (t.AddSeconds(1), 990_000), (t.AddSeconds(16), 989_024), (t.AddSeconds(17), 979_024) };
        var phaseHits = new List<DamageEvent>
        {
            new(t, You, Berk, 500, false),
            new(t.AddSeconds(0.5), You, Berk, 10_000, false),
            new(t.AddSeconds(8), You, Berk, 252_502, false),
            new(t.AddSeconds(17), You, Berk, 10_000, false),
        };
        bool phaseOk = HpCheck.Evaluate(phaseReadings, phaseHits, 1_000_000) is { Verdict: HpCheckVerdict.Match, Shielded: 252_502, OverFullHealth: false };

        Console.WriteLine($"  -> 18,561 HP lost between two readings, 18,561 counted: match, kill seen: {matchOk}");
        Console.WriteLine($"  -> a hit counted twice reads as too much: {doubledOk}; a missed hit as too little: {missingOk}");
        Console.WriteLine($"  -> the failed attempt summed in: more damage than the boss's 123,000 HP: {overFullOk}");
        Console.WriteLine($"  -> no hit-point readings, no verdict: {noReadings}");
        Console.WriteLine($"  -> damage during a shield phase (hit points frozen) set aside: {phaseOk}");
        return matchOk && doubledOk && missingOk && overFullOk && noReadings && phaseOk;
    }

    /// <summary>Solo, the local player is only ever inferred (no party roster, no frame naming it):
    /// its row must carry the name from Settings rather than "Player #id".</summary>
    private static bool RunAion2SoloLocalNameScenario()
    {
        Console.WriteLine("[selftest] Aion 2 solo: the local player shows the configured name:");
        var dir = new Aion2EntityDirectory();
        dir.SetConfiguredLocalName("Boulenbouche");
        dir.NoteClass(6326, "Spiritmaster");
        bool named = dir.InferLocalPlayer() == 6326 && dir.NameFor(6326) == "Boulenbouche" && dir.IsLocalPlayer(6326);
        Console.WriteLine($"  -> the only unnamed caster, 6326, is shown as Boulenbouche: {named}");

        // In the open world strangers around are unnamed casters too, and one hitting more than you
        // made the guess fail. Detailed stats go to the local player alone: real frames from the solo
        // Krao Cave capture (entity 11707), after a stranger (9999) out-casts it ten to one.
        using var source = new Aion2PacketCombatSource(Aion2Protocol.Load());
        var crowd = (Aion2EntityDirectory)source.Entities;
        crowd.SetConfiguredLocalName("Boulenbouche");
        crowd.NoteClass(11707, "Spiritmaster");
        for (int i = 0; i < 10; i++)
        {
            crowd.NoteClass(9999, "Ranger");
        }

        bool strangerWasGuessed = crowd.InferLocalPlayer() == 9999;
        var wire = new List<byte>();
        foreach (string hex in new[] { "008DBB5B010103508B0100", "008DBB5B010101500B0000", "008DBB5B01010612DF0400",
                     "008DBB5B010103508B0100", "008DBB5B010101500B0000", "008DBB5B01010612DF0400" })
        {
            byte[] body = Convert.FromHexString(hex);
            wire.Add((byte)(body.Length + 4));
            wire.AddRange(body);
        }

        source.Ingest(Segment(9500, wire.ToArray()));
        bool statsDecide = crowd.InferLocalPlayer() == 11707 && crowd.NameFor(11707) == "Boulenbouche" && crowd.NameFor(9999) == "Player #9999";
        Console.WriteLine($"  -> in a crowd the detailed-stats frames pick the local player over a busier stranger: {strangerWasGuessed && statsDecide}");
        return named && strangerWasGuessed && statsDecide;
    }

    /// <summary>
    /// A Cleric's Divine Aura (Canyon Urugugu capture, 2026-10-02, the layout before the patch of 16
    /// December): its first effect names itself, the Cleric's id (4350) stands behind the effects. Its
    /// hits must be Psefon's - they used to make an extra "Player #id" row.
    /// </summary>
    private static bool RunAion2NamedSummonScenario()
    {
        Console.WriteLine("[selftest] Aion 2 a Divine Aura's owner in the layout before December (real frames):");
        const string auraSpawn = "4136C3CD011F000106507365666F6EC0902C00400200B8D3450090624500005F44D235EC41FF1401C620C620620800006208000000000000000000000000000010D0010064000000F04902000100000000000000A08601000000000090D00300010101110181969800FFFFFFFFFFFFFFFF8075D52ABB030000C3CD01010200B8D3450090624500005F44070206FE10000002CD00A0000000D000360100001E00000000";
        const string auraHit = "0438EC91010600C3CD0150B00501020200000193D3386601000000BC50C2070100";
        var wire = new List<byte>();
        foreach (string hex in new[] { auraSpawn, auraHit })
        {
            byte[] body = Convert.FromHexString(hex);
            int length = body.Length + 4;
            while (length >= 0x80)
            {
                wire.Add((byte)(length & 0x7f | 0x80));
                length >>= 7;
            }

            wire.Add((byte)length);
            wire.AddRange(body);
        }

        using var source = new Aion2PacketCombatSource(Aion2Protocol.Load());
        var dir = (Aion2EntityDirectory)source.Entities;
        dir.Register(4350, "Psefon");
        source.Ingest(Segment(9900, wire.ToArray()));
        var hits = source.Poll(false).Damage;
        bool credited = hits.Count == 1 && hits[0].SourceObjectId == 4350 && hits[0].Amount == 962 && dir.SummonOwnerOf(26307) == 4350;
        Console.WriteLine($"  -> the Divine Aura's 962 is Psefon's: {credited}");
        return credited;
    }

    /// <summary>
    /// Whose is an object that appears (real frames, the names of others replaced)? Shattered Arkanis on 28 December 2026: a Cleric's Divine Aura (190566) only ever hits an add after the
    /// teleport; its hits are the Cleric's (1610), not those of an extra "Player #190566". The add (196820) starts with an effect an Elite Guardian (73523) put on it: that makes it nobody's
    /// summon. An object of Ruthilis (38594) names the player it is aimed at: its blow is not that player's. The Abyss on 16 December: a Bittercold Wind (19765) names the Chanter it is put
    /// at (2282) and hits him; it is the Sorcerer's (4151), whose id stands behind its effects.
    /// </summary>
    private static bool RunAion2WhoseObjectScenario()
    {
        Console.WriteLine("[selftest] Aion 2 whose is an object that appears (real frames since the patch of 16 December):");
        var wire = new List<byte>();
        foreach (string hex in new[]
        {
            "4136E6D00B5F000000010A4865616C65726E616D65CA902C00400200C041C400D2D7C6003ACF47B1C374430EAE01CE9A01CE9A016416000064160000000000000000000000000000A0CB020064000000F04902000100000000000000A08601000000000098110A00010101110181969800FFFFFFFFFFFFFFFF8075D52ABB030000E6D00B010200C041C400D2D7C6003ACF470702064A060000A10000000000180508416B617473756B6901000200000000000000000000000000000002CD003E080000D000EF0100002D00000000",
            "4136D4810C0C20000000DEF5230040024B709DC36F3BDBC6003ACF47F11A1543FE5D01FB8B13A6901564000000640000000000000000000000000000000000000000000000BC02000001000000000000000000000000000000000000000106061339527C2301FFFFFFFFFFFFFFFF8075D52ABB030000B3BE040108261D00407B6554C4287AD6C6003ACF471101B1EE2101FFFFFFFFFFFFFFFF8075D52ABB030000D4810C01F4669DC34041DBC6003ACF471312537C230118790000000000006C71F2BDA2010000D4810C0109261D004B709DC36F3BDBC6003ACF47110265812301FFFFFFFFFFFFFFFF8075D52ABB030000D4810C01F4669DC34041DBC6003ACF471103517C2301FFFFFFFFFFFFFFFF8075D52ABB030000D4810C01F4669DC34041DBC6003ACF471340C82EB709B80B0000000000009007F2BDA2010000AE1710C6B8F800E54233C4265FD2C6733BCF4701004400000071B21F9200",
            "0438D4810C2600E6D00B86B105010B0300000293D33866010000009D64FD3002F204F2040100",
            "4136C2AD021400000001044161687A22902C0000026F544546E46ACBC680F1CD47624C6043809F01F0F68B05F0F68B05640000006400000000000000000000000000000000000000504600005046000001000000000000000000000000000000000000000602110181969800FFFFFFFFFFFFFFFF8075D52ABB030000C2AD0201006F544546E46ACBC680F1CD47110384969800FFFFFFFFFFFFFFFF8075D52ABB030000C2AD02016F544546E46ACBC680F1CD47066EF70000004400000000",
            "0438D0BF0B0600C2AD021F83180001020000022738930901000000904EEF180100",
            "4136B59A015F0000000106546172676574CF902C004002DB1642C724CE03C6A3A5F846C47BAB42F93C01F2B901F2B9010D1500000D150000000000000000000000000000BC09030064000000F04902000100000000000000A086010000000000F00D0C00010101110181969800FFFFFFFFFFFFFFFF8075D52ABB030000B59A010102DB1642C724CE03C6A3A5F84607020637100000BD0000000000180508536F6D65626F647901000200000000000000000000000000000002CD005B020000D000CB0100002D00000000",
            "0438EA111400B59A010F28E9000203F0A5135B01000000F67F9606010100",
        })
        {
            byte[] body = Convert.FromHexString(hex);
            int length = body.Length + 4;
            while (length >= 0x80)
            {
                wire.Add((byte)(length & 0x7f | 0x80));
                length >>= 7;
            }

            wire.Add((byte)length);
            wire.AddRange(body);
        }

        using var source = new Aion2PacketCombatSource(Aion2Protocol.Load());
        var dir = (Aion2EntityDirectory)source.Entities;
        dir.Register(1610, "Healername");
        dir.Register(15139, "Aahz");
        dir.Register(2282, "Target");
        dir.NoteClass(2282, "Chanter");
        source.Ingest(Segment(9900, wire.ToArray()));
        var hits = source.Poll(false).Damage;
        bool aura = dir.SummonOwnerOf(190566) == 1610 && dir.NpcIdOf(190566) == 2920650 && hits.Any(h => h.SourceObjectId == 1610 && h.TargetObjectId == 196820 && h.Amount == 6269)
            && !hits.Any(h => h.SourceObjectId == 190566);
        bool add = dir.SummonOwnerOf(196820) is null && dir.IsKnownMonster(196820);
        bool mechanic = dir.NpcIdOf(38594) == 2920482 && dir.SummonOwnerOf(38594) is null && dir.IsKnownMonster(38594)
            && hits.Any(h => h.SourceObjectId == 38594 && h.Amount == 3183) && !hits.Any(h => h.SourceObjectId == 15139);
        bool wind = dir.SummonOwnerOf(19765) == 4151 && hits.Any(h => h.SourceObjectId == 4151 && h.TargetObjectId == 2282 && h.Amount == 790);
        Console.WriteLine($"  -> the Divine Aura's hits are its Cleric's: {aura}; an add with another monster's effect is nobody's summon: {add}; an object that names its target is not the target's: {mechanic}; a wind that names its victim is its Sorcerer's: {wind}");
        return aura && add && mechanic && wind;
    }

    /// <summary>
    /// A Sorcerer's summon, and a monster that only looks like one (Draupnir capture, 2026-10-02,
    /// party with one Sorcerer, MaRio = 15422). Phantasmal Lakshmi (39081) strikes MaRio's Steel
    /// Barrier: a tick frame naming the monster with MaRio's Sorcerer effect. That made Lakshmi
    /// "MaRio's summon" and her blows on the party his damage. The Bittercold Wind (25323) that MaRio
    /// summons next, hitting Lakshmi with a Sorcerer skill, is his.
    /// </summary>
    private static bool RunAion2ShieldIsNoSummonScenario()
    {
        Console.WriteLine("[selftest] Aion 2 shield tick vs Sorcerer summon (real Draupnir frames):");
        const string lakshmiSpawn = "4136A9B1020C2200014123000002B9331CC7DC0BA3C6005C28C600600142001701E0C65BE0C65B640000006400000000000000000000000000000000000000000000000000000001000000000000000000000000000000000000000603110181969800FFFFFFFFFFFFFFFF8075D52ABB030000A9B1020128B9331CC7DC0BA3C6005C28C6110284969800FFFFFFFFFFFFFFFF8075D52ABB030000A9B10201B9331CC7DC0BA3C6005C28C61103BC060000FFFFFFFFFFFFFFFF8075D52ABB030000A9B10205B9331CC7DC0BA3C6005C28C601002D0000000301EE020000EE020000B67153BE00";
        const string barrierTick = "0538BE780AA9B102C4020B535C5AEA02C052E700";
        const string windSpawn = "4136EBC5011F00004B8E2C004002B9331CC7DC0BA3C6005C28C648E9AE43C3F801B645B6457A0D00007A0D0000000000000000000000000000508B010064000000F04902000100000000000000A08601000000000000E20400010101110181969800FFFFFFFFFFFFFFFF8075D52ABB030000EBC5010102B9331CC7DC0BA3C6005C28C60702063E3C000002CD008C050000D000310100002D00000000";
        const string windHit = "0438A9B1021400EBC5018227E9000302D36E135B01000000F2529105010100";
        var wire = new List<byte>();
        foreach (string hex in new[] { lakshmiSpawn, barrierTick, windSpawn, windHit })
        {
            byte[] body = Convert.FromHexString(hex);
            int length = body.Length + 4;
            while (length >= 0x80)
            {
                wire.Add((byte)(length & 0x7f | 0x80));
                length >>= 7;
            }

            wire.Add((byte)length);
            wire.AddRange(body);
        }

        using var source = new Aion2PacketCombatSource(Aion2Protocol.Load());
        var dir = (Aion2EntityDirectory)source.Entities;
        dir.Register(15422, "MaRio");
        dir.NoteClass(15422, "Sorcerer");
        dir.NoteParty(new[] { "MaRio" }, new DateTime(2026, 9, 22, 20, 0, 0, DateTimeKind.Utc));
        source.Ingest(Segment(9900, wire.ToArray()));
        var hits = source.Poll(false).Damage;
        bool lakshmiStaysMonster = dir.SummonOwnerOf(39081) is null && dir.IsKnownMonster(39081)
            && !hits.Any(h => h.SourceObjectId == 15422 && h.TargetObjectId == 15422);
        bool windIsMaRios = hits.Any(h => h.SourceObjectId == 15422 && h.TargetObjectId == 39081 && h.Skill == "Bittercold Wind")
            && dir.SummonOwnerOf(25323) == 15422;
        Console.WriteLine($"  -> Lakshmi stays a monster: {lakshmiStaysMonster}, Bittercold Wind is MaRio's: {windIsMaRios}");
        return lakshmiStaysMonster && windIsMaRios;
    }

    /// <summary>
    /// The program started inside the instance and never saw the boss appear (Ludra, 81703, 2026-12-27): a Sorcerer (7842) casts, his Bittercold Wind (151689) appears and announces two hits
    /// on her without damage before the first real one. The wind is his, and the boss stays no player - else her casts and her health bar are hidden for the rest of the fight. Real frames.
    /// </summary>
    private static bool RunAion2WindOnUnseenBossScenario()
    {
        Console.WriteLine("[selftest] Aion 2 a Sorcerer's wind on a boss whose appearance was missed (real frames, Ludra):");
        var wire = new List<byte>();
        foreach (string hex in new[]
        {
            "0438A7FE040000A23D1628E9007202A4A8135B010000009B85010100",
            "413689A1095F00000000D0902C004002000000C0007C9FC600999647E5939E4388E10197B70197B701C3110000C31100000000000000000000000000001CC8020064000000F04902000100000000000000A08601000000000070460D00010101110181969800FFFFFFFFFFFFFFFF8075D52ABB03000089A1090102000000C0007C9FC600999647070206A21E0000A10000000000180508416B617473756B6901000200000000000000000000000000000002CD0074160000D000EB0100002D00000000",
            "0438A7FE04000089A1091928E9000202D1A9135B010000009B85010100",
            "0438A7FE04000089A1091928E9000202D2A9135B010000009B85010100",
            "0438A7FE04160089A1091928E9000202880000D8A9135B010000009B850188BB010100",
            "0438A7FE04140089A1091928E9000203D9A9135B010000009B8501876D010100",
        })
        {
            byte[] body = Convert.FromHexString(hex);
            int length = body.Length + 4;
            while (length >= 0x80)
            {
                wire.Add((byte)(length & 0x7f | 0x80));
                length >>= 7;
            }

            wire.Add((byte)length);
            wire.AddRange(body);
        }

        using var source = new Aion2PacketCombatSource(Aion2Protocol.Load());
        var dir = (Aion2EntityDirectory)source.Entities;
        source.Ingest(Segment(9900, wire.ToArray()));
        var hits = source.Poll(false).Damage;
        bool his = hits.Count > 0 && hits.All(h => h.SourceObjectId == 7842 && h.TargetObjectId == 81703) && dir.SummonOwnerOf(151689) == 7842;
        bool boss = !dir.IsKnownPlayer(81703);
        dir.HitPoints.Note(81703, DateTime.UtcNow, 194_508_974);
        dir.NoteClass(81703, "Sorcerer");
        bool guarded = !dir.IsKnownPlayer(81703);
        Console.WriteLine($"  -> the wind's hits are the Sorcerer's: {his}; the boss is no player: {boss}; not even next to a class skill: {guarded}");
        return his && boss && guarded;
    }

    /// <summary>
    /// Two Sorcerers in one party (Draupnir capture, 2026-10-02 23:00): Lumy (15882) and Aurulio
    /// (16061) both summon Bittercold Winds on the same monster (46522). Each cast is announced by a
    /// no-damage frame just before the wind appears, and each wind strikes with its owner's variant
    /// of the skill (Lumy 1528024x, Aurulio 1528003x). Frames in capture order.
    /// </summary>
    private static bool RunAion2TwoSorcerersScenario()
    {
        Console.WriteLine("[selftest] Aion 2 two Sorcerers' summons (real Draupnir frames):");
        const string monsterSpawn = "4136BAEB020C22000341230000028B6CCCC64DE0044600C8D7C50098B24300FE01E0C65BE0C65B640000006400000000000000000000000000000000000000000000000000000001000000000000000000000000000000000000000603110181969800FFFFFFFFFFFFFFFF8075D52ABB030000BAEB0201288B6CCCC64DE0044600C8D7C5110284969800FFFFFFFFFFFFFFFF8075D52ABB030000BAEB02018B6CCCC64DE0044600C8D7C51103BC060000FFFFFFFFFFFFFFFF8075D52ABB030000BAEB02058B6CCCC64DE0044600C8D7C501002D0000000301EE020000EE0200000E7253C500";
        const string lumyCast = "0438BAEB0200008A7C7028E9004B02D5CB135B020000008A640200";
        const string lumyWindSpawn = "4136FC80011F0000D2902C004002B1E2BDC649CAFD4500B8D8C5D61EC340560401D24BD24B5A0E00005A0E0000000000000000000000000000E4B5010064000000F04902000100000000000000A086010000000000CE180500010101110181969800FFFFFFFFFFFFFFFF8075D52ABB030000FC80010102B1E2BDC649CAFD4500B8D8C50702060A3E000002CD001A090000D000330100002D00000000";
        const string lumyWindHit = "0438BAEB021400FC80017328E9000203F7CC135B010000008A64C30C010100";
        const string aurulioCast = "0438BAEB020000BD7D9E27E900CF02CD79135B020000009E550200";
        const string aurulioWindSpawn = "4136E3A3021F00000A8F2C004002B1E2BDC649CAFD4500B8D8C5E7420543C35E01EF3FEF3FD00E0000D00E0000000000000000000000000000508B010064000000F04902000100000000000000A08601000000000000E20400010101110181969800FFFFFFFFFFFFFFFF8075D52ABB030000E3A3020102B1E2BDC649CAFD4500B8D8C5070206BD3E000002CD00AA000000D0003C0100002D00000000";
        const string aurulioWindHit = "0438BAEB020400E3A302A127E9000203EF7A135B010000009E55DC070100";
        var wire = new List<byte>();
        foreach (string hex in new[] { monsterSpawn, lumyCast, lumyWindSpawn, lumyWindHit, aurulioCast, aurulioWindSpawn, aurulioWindHit })
        {
            byte[] body = Convert.FromHexString(hex);
            int length = body.Length + 4;
            while (length >= 0x80)
            {
                wire.Add((byte)(length & 0x7f | 0x80));
                length >>= 7;
            }

            wire.Add((byte)length);
            wire.AddRange(body);
        }

        using var source = new Aion2PacketCombatSource(Aion2Protocol.Load());
        var dir = (Aion2EntityDirectory)source.Entities;
        dir.Register(15882, "Lumy");
        dir.Register(16061, "Aurulio");
        dir.NoteClass(15882, "Sorcerer");
        dir.NoteClass(16061, "Sorcerer");
        dir.NoteParty(new[] { "Lumy", "Aurulio" }, new DateTime(2026, 9, 22, 20, 0, 0, DateTimeKind.Utc));
        source.Ingest(Segment(9900, wire.ToArray()));
        var hits = source.Poll(false).Damage;
        bool lumys = hits.Any(h => h.SourceObjectId == 15882 && h.Skill == "Bittercold Wind") && dir.SummonOwnerOf(16508) == 15882;
        bool aurulios = hits.Any(h => h.SourceObjectId == 16061 && h.Skill == "Bittercold Wind") && dir.SummonOwnerOf(37347) == 16061;
        Console.WriteLine($"  -> Lumy's wind is Lumy's: {lumys}, Aurulio's wind is Aurulio's: {aurulios}");
        return lumys && aurulios;
    }

    /// <summary>The latest roster frame is the group: a member who left is gone at once, not 90 s later.</summary>
    private static bool RunAion2RosterReplacesPartyScenario()
    {
        Console.WriteLine("[selftest] Aion 2 party roster: the latest frame replaces the earlier one:");
        using var source = new Aion2PacketCombatSource(Aion2Protocol.Load());
        var dir = (Aion2EntityDirectory)source.Entities;
        var at = new DateTime(2026, 10, 17, 20, 0, 0, DateTimeKind.Utc);
        dir.NoteParty(new[] { "Aahz", "Skeeve", "Chumley" }, at);
        bool three = dir.PartyNames.Count == 3;
        dir.NoteParty(new[] { "Aahz" }, at.AddSeconds(3));
        bool alone = dir.PartyNames.Count == 1 && dir.PartyNames.Contains("Aahz");
        Console.WriteLine($"  -> three members listed: {three}; the next frame names the local player alone, the others are gone: {alone}");
        return three && alone;
    }

    /// <summary>
    /// A player's guild on a server other than Kaisinel (Draupnir capture, 2026-10-02 22:35): the
    /// nickname frame of Miliria (16372) carries her server id 1303 (17 05) and her guild
    /// "Convèrgence" further on. The frame is its real prefix, cut after the guild name.
    /// </summary>
    private static bool RunAion2GuildScenario()
    {
        Console.WriteLine("[selftest] Aion 2 guild behind the server id (real Draupnir nickname frame, server 1303):");
        const string nickname = "4536F47F0320A00107074D696C697269611E00000001028012869FD3C63950104700CB0947753F804366B601F142F1420A0C00000A0C00000000000000000000B0940100B094010000000000F049020001000000A0860100A086010084DE010000E2040001000000017FD3CC011705EA000000000017050C436F6E76C3A87267656E636501000200";
        byte[] body = Convert.FromHexString(nickname);
        var wire = new List<byte>();
        int length = body.Length + 4;
        while (length >= 0x80)
        {
            wire.Add((byte)(length & 0x7f | 0x80));
            length >>= 7;
        }

        wire.Add((byte)length);
        wire.AddRange(body);

        using var source = new Aion2PacketCombatSource(Aion2Protocol.Load());
        var dir = (Aion2EntityDirectory)source.Entities;
        source.Ingest(Segment(9900, wire.ToArray()));
        source.Poll(false);
        bool ok = dir.NameFor(16372) == "Miliria" && dir.GuildOf(16372) == "Convèrgence";
        Console.WriteLine($"  -> Miliria of guild Convèrgence: {ok}");

        // A player without a guild (Jungkook, 3999, Draupnir capture 23:00): no guild run in the frame, and the
        // bytes near its end that look like "server id + name" ("odd") are no guild.
        const string noGuild = "45369F1F0530A40107084A756E676B6F6F6B1100000001010892A84BE347FD81C3C7C01134467AE0B0438FFB181395443D8802C398BFCF4101B41ACD4E64090000640900000000000000000000B8B40100B8B4010048580000F049020001000000A0860100A08601000A1400005C120500017FD3CC01A96B220117050A1111E1FA2B08FFFFFFFFFFFFFFFF8075D52ABB0300009F1F04001E0CD147F387324700FEDA461116019C3308FFFFFFFFFFFFFFFF8075D52ABB0300009F1F031E0CD147F387324700FEDA46111D41A93608FFFFFFFFFFFFFFFF8075D52ABB0300009F1F031E0CD147F387324700FEDA46111E61153208FFFFFFFFFFFFFFFF8075D52ABB0300009F1F081E0CD147F387324700FEDA461121E12F3808FFFFFFFFFFFFFFFF8075D52ABB0300009F1F021E0CD147F387324700FEDA46112281B63908FFFFFFFFFFFFFFFF8075D52ABB0300009F1F021E0CD147F387324700FEDA46112321082F08FFFFFFFFFFFFFFFF8075D52ABB0300009F1F031E0CD147F387324700FEDA46113B81812D08FFFFFFFFFFFFFFFF8075D52ABB0300009F1F0C7D39DF47E2B03AC700504C46113CC18E3008FFFFFFFFFFFFFFFF8075D52ABB0300009F1F08B87D39DF47E2B03AC700504C46119704A1223508FFFFFFFFFFFFFFFF8075D52ABB0300009F1F07C2A4DE472F4E3BC700304C460FB7A793060A0100000000000000000000000000030000000000000000000000000EB688890C0A0200000000000000005758CA010003000000000000000000000000BB0E570F8B0C000300000000000000002860CA0100030000000000000000000000000E787B860C000400000000000000001D0ECA010003000000000000000000000000BB0E1802880C000500000000000000001E0ECA0100030000000000000000000000000EF8958C0C00060000000000000000098FCA010003000000000000000000000000BB0E9E1C8E0C000700000000000000000000000000030000000000000000000000000E82CA8F0C000800000000000000002B60CA010003000000000000000000000000BB0E785C7C12000900000000000000000000000000030000000000000000000000000E1EE37D12000A0000000000000000000000000003000000000000000000000000BB0E25317E12000B00000000000000000000000000030000000000000000000000000E00000000000C0000000000000000000000000000BB0E00000000000D00000000000000000000000000000E00000000000E00000000000000000000000000007B0E00000000000F00000000000000000000000000000E0801409403000000170504CD003C000000CE0048F4FFFFD00037010000270248F4FFFF2900000000000000DE020000DE020C80646456646456643072646E6464641664647864646464647488644C64646464646464648C9794947C64645A64649C31646D799465206F3B64656464345465657952746F64655B6F786465977952649C799F30276488486C00006464646664646464646451977F6464646457B96C7201010201010264646479736766FF0026FF4D00220D0D271A1A64FFFFFFFFFFFF0000FFFFFF591C1C650202020202023C28660000006F32549A825EC766300F0683006773493C64006E6E5B1C0A3D3C006E8484846E6F0066260D0D460000680A0808500000006F571F1F6E6F00006E7E7E7E6F6F006F0100002900006A3D30233D000066380B0DAC0079056EFFFFFF6E6F0065200C083D6C190C036F6464650D0E0E";
        byte[] noGuildBody = Convert.FromHexString(noGuild);
        var noGuildWire = new List<byte>();
        int noGuildLength = noGuildBody.Length + 4;
        while (noGuildLength >= 0x80)
        {
            noGuildWire.Add((byte)(noGuildLength & 0x7f | 0x80));
            noGuildLength >>= 7;
        }

        noGuildWire.Add((byte)noGuildLength);
        noGuildWire.AddRange(noGuildBody);
        source.Ingest(Segment(9900 + (uint)wire.Count, noGuildWire.ToArray()));
        source.Poll(false);
        bool none = dir.NameFor(3999) == "Jungkook" && dir.GuildOf(3999) is null;
        Console.WriteLine($"  -> Jungkook without a guild gets none: {none}");
        return ok && none;
    }

    /// <summary>The roster of the Draupnir run (the real frame of the test above) carries each member's combat power behind the name; the brief drop on entering an instance
    /// (158,256 read as 117,350 and 127,372 in every member of a party on 2026-11-01) must not replace it, a drop that stays must.</summary>
    private static bool RunAion2RosterCombatPowerScenario()
    {
        Console.WriteLine("[selftest] Aion 2 party roster: combat power per member, the drop on entering an instance is not taken:");
        const string roster = "0297B86E030009466C7574736368696505DF2709000003F1AC030000000009FF0203051E01F1AC0300000000090C42757474657266696E676572200000002D000000F30200000009D61004D396000000000000000F0000000000000001011E024CBE030000001505044C756D791A0000002D000000EA0300001505D61004D8CC00000000000000470000000000000001011E03627003000000000907417572756C696F1B0000002D000000E20300000009D61004E3AF000000000000004B0000000000000001011E04D730040000001505064B65726175740A0000002D00000083030000071505D6100417B100000000000000200000000000000001011E05068E0300000017050C426F756C656E626F75636865150000002D000000910400001705D6100423D70000000000000034000000000000000101000A";
        byte[] body = Convert.FromHexString(roster);
        var wire = new List<byte>();
        int length = body.Length + 4;
        while (length >= 0x80)
        {
            wire.Add((byte)(length & 0x7f | 0x80));
            length >>= 7;
        }

        wire.Add((byte)length);
        wire.AddRange(body);

        using var source = new Aion2PacketCombatSource(Aion2Protocol.Load());
        var dir = (Aion2EntityDirectory)source.Entities;
        source.Ingest(Segment(9900, wire.ToArray()));
        source.Poll(false);
        bool read = dir.CombatPowerOfName("Butterfinger") == 38611 && dir.CombatPowerOfName("Lumy") == 52440 && dir.CombatPowerOfName("Aurulio") == 45027
            && dir.CombatPowerOfName("Keraut") == 45335 && dir.CombatPowerOfName("Boulenbouche") == 55075 && dir.CombatPowerOfName("Nobody") is null;

        Console.WriteLine($"  -> read: {dir.CombatPowerOfName("Butterfinger")} {dir.CombatPowerOfName("Lumy")} {dir.CombatPowerOfName("Aurulio")} {dir.CombatPowerOfName("Keraut")} {dir.CombatPowerOfName("Boulenbouche")}");
        var t = new DateTime(2026, 11, 1, 19, 9, 32, DateTimeKind.Utc);
        dir.NotePartyPower("Pencilgon", 158_256, t);
        dir.NotePartyPower("Pencilgon", 117_350, t.AddSeconds(1));
        dir.NotePartyPower("Pencilgon", 127_372, t.AddSeconds(2));
        bool dropIgnored = dir.CombatPowerOfName("Pencilgon") == 158_256;
        dir.NotePartyPower("Pencilgon", 158_256, t.AddSeconds(7));
        dir.NotePartyPower("Pencilgon", 158_296, t.AddSeconds(60));
        bool rise = dir.CombatPowerOfName("Pencilgon") == 158_296;
        // another preset: the lower value stays for good
        dir.NotePartyPower("Pencilgon", 120_000, t.AddSeconds(100));
        dir.NotePartyPower("Pencilgon", 120_000, t.AddSeconds(110));
        bool heldTooShort = dir.CombatPowerOfName("Pencilgon") == 158_296;
        dir.NotePartyPower("Pencilgon", 120_100, t.AddSeconds(125));
        bool dropTaken = dir.CombatPowerOfName("Pencilgon") == 120_100;
        dir.NotePartyPower("Arena", 397_228, t);
        bool arenaIgnored = dir.CombatPowerOfName("Arena") is null;
        Console.WriteLine($"  -> read from the roster: {read}; drop on entering ignored: {dropIgnored}; rise taken: {rise}; low value too short: {heldTooShort}; low value that holds: {dropTaken}; arena value left out: {arenaIgnored}");
        return read && dropIgnored && rise && heldTooShort && dropTaken && arenaIgnored;
    }

    /// <summary>
    /// A passer-by in Verteron whose name is nine Chinese characters, 27 bytes (kill notice of 2026-12-29 17:34:10, here with made-up names): names were read up to 24 bytes only, and he stood in the
    /// damage list as "Player #12365" although the game had named him. A name has twelve characters at most, up to 36 bytes; 25 plain letters in a row are no name.
    /// </summary>
    private static bool RunAion2LongNameScenario()
    {
        Console.WriteLine("[selftest] Aion 2 names longer than 24 bytes:");
        static byte[] Notice(int id, string name)
        {
            byte[] text = System.Text.Encoding.UTF8.GetBytes(name);
            var body = new List<byte>(Convert.FromHexString("048D97ED0151681E01")) { (byte)(id & 0x7f | 0x80), (byte)(id >> 7), 0x18, 0x05, (byte)text.Length };
            body.AddRange(text);
            body.AddRange(Convert.FromHexString("0B53616D706C654C6567696F010000000000000100"));
            body.Insert(0, (byte)(body.Count + 4));
            return body.ToArray();
        }

        const string Chinese = "示例玩家的长名字啊", Twelve = "가나다라마바사아자차카타";
        byte[] real = Convert.FromHexString("42048D97ED0151681E01CD6018051BE7A4BAE4BE8BE78EA9E5AEB6E79A84E995BFE5908DE5AD97E5958A0B53616D706C654C6567696F010000000000000100");
        using var source = new Aion2PacketCombatSource(Aion2Protocol.Load());
        source.Ingest(Segment(9900, Notice(12365, Chinese).Concat(Notice(5001, Twelve)).Concat(Notice(5002, new string('a', 25))).ToArray()));
        source.Poll(false);
        var dir = (Aion2EntityDirectory)source.Entities;
        bool same = Notice(12365, Chinese).SequenceEqual(real), chinese = dir.NameFor(12365) == Chinese, twelve = dir.NameFor(5001) == Twelve, letters = dir.NameFor(5002) is null;
        Console.WriteLine($"  -> the frame as the game sends it: {same}; nine Chinese characters: {chinese}; twelve Korean ones: {twelve}; 25 letters are no name: {letters}");
        return same && chinese && twelve && letters;
    }

    /// <summary>
    /// The meter started inside a dungeon (Draupnir capture replayed from 23:08:20, 2026-10-02):
    /// the real party roster names Butterfinger, Lumy, Aurulio, Keraut and Boulenbouche with their
    /// class codes (32 Cleric, 26/27 Sorcerer, 10 Templar, 21 Elementalist). Keraut, Lumy and
    /// Aurulio are named, the local player is Boulenbouche, and the Cleric 3415 fights the boss
    /// unnamed: being the party's only Cleric without an id, it is Butterfinger. A Cleric that
    /// used two skills only (a summon whose owner is unknown) does not count.
    /// </summary>
    private static bool RunAion2PartyByClassScenario()
    {
        Console.WriteLine("[selftest] Aion 2 party member named by class (real Draupnir roster):");
        const string roster = "0297B86E030009466C7574736368696505DF2709000003F1AC030000000009FF0203051E01F1AC0300000000090C42757474657266696E676572200000002D000000F30200000009D61004D396000000000000000F0000000000000001011E024CBE030000001505044C756D791A0000002D000000EA0300001505D61004D8CC00000000000000470000000000000001011E03627003000000000907417572756C696F1B0000002D000000E20300000009D61004E3AF000000000000004B0000000000000001011E04D730040000001505064B65726175740A0000002D00000083030000071505D6100417B100000000000000200000000000000001011E05068E0300000017050C426F756C656E626F75636865150000002D000000910400001705D6100423D70000000000000034000000000000000101000A";
        byte[] body = Convert.FromHexString(roster);
        var wire = new List<byte>();
        int length = body.Length + 4;
        while (length >= 0x80)
        {
            wire.Add((byte)(length & 0x7f | 0x80));
            length >>= 7;
        }

        wire.Add((byte)length);
        wire.AddRange(body);

        using var source = new Aion2PacketCombatSource(Aion2Protocol.Load());
        var dir = (Aion2EntityDirectory)source.Entities;
        dir.SetConfiguredLocalName("Boulenbouche");
        dir.Register(8485, "Keraut");
        dir.Register(15882, "Lumy");
        dir.Register(16061, "Aurulio");
        foreach ((int id, string cls) in new[] { (8485, "Templar"), (15882, "Sorcerer"), (16061, "Sorcerer"), (2657, "Elementalist"), (3415, "Cleric"), (39712, "Cleric") })
        {
            dir.NoteClass(id, cls);
        }

        for (int i = 0; i < 10; i++)
        {
            dir.NoteDetailedStats(2657);
        }

        source.Ingest(Segment(9900, wire.ToArray()));
        source.Poll(false);
        const int Boss = 21098;
        dir.NoteMonsterHit(8485, Boss, 12060140);
        dir.NoteMonsterHit(39712, Boss, 17150002);
        dir.NoteMonsterHit(39712, Boss, 17150003);
        bool notYet = dir.NameFor(3415) == "Player #3415";
        foreach (int skill in new[] { 17730001, 17010000, 17020000, 17040000 })
        {
            dir.NoteMonsterHit(3415, Boss, skill);
        }

        bool named = dir.NameFor(3415) == "Butterfinger" && dir.NameFor(39712) == "Player #39712";
        Console.WriteLine($"  -> unnamed until the Cleric is told from a summon: {notYet}; then Butterfinger, the summon left alone: {named}");
        return notYet && named;
    }

    // The party roster of the Canyon Urugugu run (2026-10-03): Azaëde, Boulenbouche, Kayzia, Knouo, Saydo.
    private const string CanyonUruguguRoster = "0297723205001244C3A97061727420696D6DC3A9646961742E05CC2709000003038C030000001705FF0203051E01038C03000000170507417A61C3AB6465220000002D000000D60500001705D210048F1901000000000000320000000000000001011E02068E0300000017050C426F756C656E626F75636865150000002D000000780500001705D21004BEF900000000000000370000000000000001011E03E14E030000001705064B61797A69611E0000002D000000060700001705D21004A149010000000000003C0000000000000001011E04AC8603000000FD08054B6E6F756F100000002D000000AB05000001FD08D210040718010000000000004400000000000000010200050000000000000000000000000000000000000000000400000000000000000000000004";

    /// <summary>
    /// Canyon Urugugu, recording started mid-fight (2026-10-03): the real party roster lists Azaëde,
    /// a name of 6 characters and 7 bytes - counting characters dropped her from the party. And a
    /// Divine Aura (46606) whose spawn was never seen hits Divine Auldor (36047): the party's only
    /// Cleric, Kayzia (250), owns it.
    /// </summary>
    private static bool RunAion2AccentAndLeftoverSummonScenario()
    {
        Console.WriteLine("[selftest] Aion 2 accented party member and a summon from before the recording (real Canyon Urugugu frames):");
        const string auraHit = "0438CF990224008EEC0286B10501020293D3386601000000DA65A516029D029D020100";
        var wire = new List<byte>();
        foreach (string hex in new[] { CanyonUruguguRoster, auraHit })
        {
            byte[] body = Convert.FromHexString(hex);
            int length = body.Length + 4;
            while (length >= 0x80)
            {
                wire.Add((byte)(length & 0x7f | 0x80));
                length >>= 7;
            }

            wire.Add((byte)length);
            wire.AddRange(body);
        }

        using var source = new Aion2PacketCombatSource(Aion2Protocol.Load());
        var dir = (Aion2EntityDirectory)source.Entities;
        dir.Register(250, "Kayzia");
        dir.NoteClass(250, "Cleric");
        source.Ingest(Segment(9900, wire.ToArray()));
        var hits = source.Poll(false).Damage;
        bool azaede = dir.PartyNames.Contains("Aza\u00EBde") && dir.PartyNames.Contains("Kayzia");
        bool aura = hits.Count == 1 && hits[0].SourceObjectId == 250 && dir.SummonOwnerOf(46606) == 250;
        Console.WriteLine($"  -> Azaëde in the party: {azaede}; the Divine Aura's hit is Kayzia's: {aura}");
        return azaede && aura;
    }

    /// <summary>
    /// The party roster prints two server ids per member: in front of the name and behind it. For SaintlyOrder they differ (2306 / 2303), and NC lists him on Triniel (2303);
    /// the id behind the name was right for every player of that kind checked against NC. Real frame (2026-10-17, party of Aahz).
    /// </summary>
    private static bool RunAion2RosterHomeServerScenario()
    {
        Console.WriteLine("[selftest] Aion 2 party roster: the server id behind the name wins (real frame, SaintlyOrder 2306 in front, 2303 behind):");
        const string roster = "0297DB1A160009666173742072756E20051B2809000003A6A4020000000709EF0202051E01A6A4020000000709025242130000002D000000FC0800000709EA10043A9E010000000000001A0000000000000001001E021BA40200000007090352796E180000002D000000650800000709070904C735010000000000005A0000000000000001011E0376050300000004090C53656E74616948656E706169100000002D0000003F0800000409EA1004C99301000000000000950000000000000001001E04353B030000001805044161687A060000002D000000DE090000071805EA1001390902000000000000C40000000000000001001E05DD1A0300000002090C5361696E746C794F72646572230000002D00000049080000FF08EA10033F8701000000000000330000000000000001000009";
        byte[] body = Convert.FromHexString(roster);
        var wire = new List<byte>();
        int length = body.Length + 4;
        while (length >= 0x80)
        {
            wire.Add((byte)(length & 0x7f | 0x80));
            length >>= 7;
        }

        wire.Add((byte)length);
        wire.AddRange(body);
        using var source = new Aion2PacketCombatSource(Aion2Protocol.Load());
        var dir = (Aion2EntityDirectory)source.Entities;
        source.Ingest(Segment(9900, wire.ToArray()));
        source.Poll(false);
        bool saintly = dir.ServerIdOfName("SaintlyOrder") == 2303;
        bool others = dir.ServerIdOfName("RB") == 2311 && dir.ServerIdOfName("SentaiHenpai") == 2308 && dir.ServerIdOfName("Aahz") == 1304;
        Console.WriteLine($"  -> SaintlyOrder on 2303: {saintly}; RB 2311, SentaiHenpai 2308, Aahz 1304 (the shifted Kaisinel layout): {others}");
        return saintly && others;
    }

    /// <summary>A list entry never replaces the server of a player in view: the lists (friend, legion, character window, party roster) hold namesakes of other sides and servers too
    /// (hundreds of names in one frame; valid ids of other characters ended up as the server of 0.3-2 % of a world boss crowd, 2026-10-26).</summary>
    private static bool RunAion2ViewedServerScenario()
    {
        Console.WriteLine("[selftest] Aion 2 server of a name: the player in view wins over every list entry:");
        var dir = new Aion2EntityDirectory();
        dir.NoteServerOfName("Dan", 1306);
        dir.NoteHomeServerOfName("Dan", 1303); // a list before he came into view
        dir.NoteServerOfNameInView("Dan", 2304); // his own frame
        dir.NoteServerOfName("Dan", 1306);
        dir.NoteHomeServerOfName("Dan", 1303); // lists after it
        bool viewed = dir.ServerIdOfName("Dan") == 2304;
        dir.NoteServerOfNameInView("Dan", 2305); // another player of that name comes into view: his frame is the newer word
        bool newer = dir.ServerIdOfName("Dan") == 2305;
        dir.NoteServerOfName("Eve", 1306);
        dir.NoteHomeServerOfName("Eve", 1303); // a name only the lists know keeps the old rule: the second id wins
        bool listOnly = dir.ServerIdOfName("Eve") == 1303;
        Console.WriteLine($"  -> in view 2304 against lists 1306 / 1303, before and after: {viewed}; another one in view 2305 replaces him: {newer}; a name only in the lists: the second id 1303: {listOnly}");
        return viewed && newer && listOnly;
    }

    /// <summary>The second id of a roster member can have a marker byte in front: read from the marker it looked like another server (2823, 2305, 2307); a real second id still wins.</summary>
    private static bool RunAion2RosterBogusServerScenario()
    {
        Console.WriteLine("[selftest] Aion 2 party roster: a marker byte in front of the second id is not read as part of it (Munin 2313 was 2305/2307, Zemurru 2315 was 2823), a real second id still wins:");
        // marker: the byte some frames put in front of the second id (0 = none); the id is then repeated, as the game does
        static void Member(List<byte> body, ushort before, string name, ushort behind, byte marker = 0)
        {
            body.Add((byte)before);
            body.Add((byte)(before >> 8));
            byte[] text = System.Text.Encoding.UTF8.GetBytes(name);
            body.Add((byte)text.Length);
            body.AddRange(text);
            body.AddRange(new byte[] { 24, 0, 0, 0, 45, 0, 0, 0, 0, 0, 0, 0 });
            if (marker != 0)
            {
                body.Add(marker);
            }

            body.AddRange(new byte[] { (byte)behind, (byte)(behind >> 8), (byte)behind, (byte)(behind >> 8), 4, 0 });
        }

        var body = new List<byte> { 0x02, 0x97 };
        Member(body, 2315, "Munina", 2315, marker: 7);
        Member(body, 2313, "Raikishi", 2313, marker: 3);
        Member(body, 2313, "Jaykuwalen", 2313, marker: 1);
        Member(body, 2311, "Ludrana", 2303);
        var wire = new List<byte>();
        int length = body.Count + 4;
        while (length >= 0x80)
        {
            wire.Add((byte)(length & 0x7f | 0x80));
            length >>= 7;
        }

        wire.Add((byte)length);
        wire.AddRange(body);
        using var source = new Aion2PacketCombatSource(Aion2Protocol.Load());
        var dir = (Aion2EntityDirectory)source.Entities;
        source.Ingest(Segment(9900, wire.ToArray()));
        source.Poll(false);
        bool bogus = dir.ServerIdOfName("Munina") == 2315 && dir.ServerIdOfName("Raikishi") == 2313 && dir.ServerIdOfName("Jaykuwalen") == 2313;
        bool real = dir.ServerIdOfName("Ludrana") == 2303;
        bool table = Aion2Servers.IsKnown(1304) && Aion2Servers.IsKnown(2315) && !Aion2Servers.IsKnown(2823) && !Aion2Servers.IsKnown(1801);
        Console.WriteLine($"  -> Munina (marker 07) 2315, Raikishi (03) and Jaykuwalen (01) 2313: {bogus}; Ludrana's real second id 2303 wins: {real}; the table knows 1304 and 2315 but not 2823 and 1801: {table}");
        return bogus && real && table;
    }

    /// <summary>The eight bytes in front of a roster member's name are his permanent character id: the number (lower 48 bits) goes to the upload, the server in the upper 16 bits is the one he was created on and
    /// is not the server he is on after a transfer (Cryboh of 2026-11-29: created on Nemon 2309, on Israphel 2301 behind the name, number 184116).</summary>
    private static bool RunAion2RosterCharacterNumberScenario()
    {
        Console.WriteLine("[selftest] Aion 2 party roster: the character number in front of the name goes to the upload, the server behind the name still wins:");
        var body = new List<byte> { 0x02, 0x97, 0x00, 0x00 };
        byte[] text = System.Text.Encoding.UTF8.GetBytes("Cryboh");
        ulong dbid = ((ulong)2309 << 48) | 184116UL;
        body.AddRange(BitConverter.GetBytes(dbid));
        body.Add((byte)text.Length);
        body.AddRange(text);
        body.AddRange(new byte[] { 24, 0, 0, 0, 45, 0, 0, 0, 0x46, 0x0b, 0, 0 });
        body.AddRange(new byte[] { 0xfd, 0x08, 0xfd, 0x08, 4, 0 }); // 2301 behind the name, repeated
        var wire = new List<byte>();
        int length = body.Count + 4;
        while (length >= 0x80)
        {
            wire.Add((byte)(length & 0x7f | 0x80));
            length >>= 7;
        }

        wire.Add((byte)length);
        wire.AddRange(body);
        using var source = new Aion2PacketCombatSource(Aion2Protocol.Load());
        var dir = (Aion2EntityDirectory)source.Entities;
        source.Ingest(Segment(9910, wire.ToArray()));
        source.Poll(false);
        bool number = dir.CharacterIdOf("Cryboh", 2301) == 184116 && dir.CharacterIdOf("Cryboh", 2309) == 184116 && dir.CharacterIdOf("Nobody", 2301) == 0;
        bool server = dir.ServerIdOfName("Cryboh") == 2301;
        Console.WriteLine($"  -> character number 184116 for Cryboh on either server, none for a stranger: {number}; his server is 2301 (behind the name), not 2309 (where he was created): {server}");
        return number && server;
    }

    /// <summary>
    /// Canyon Urugugu again (2026-10-03, recording started mid-fight): Boulenbouche's Ancient Spirit
    /// (55023) hits Divine Auldor (36047) with its basic attack (100051), an id that names no class.
    /// Its first hit comes before anyone is known and stays its own; once the roster names
    /// Boulenbouche, the party's only Spiritmaster, the next one is his - and the first is handed
    /// over to him (Reattribute). Before, the spirit stayed a "Player #55023" row for the whole run.
    /// </summary>
    private static bool RunAion2SpiritBasicAttackScenario()
    {
        Console.WriteLine("[selftest] Aion 2 a spirit's basic attack from before the recording (real Canyon Urugugu frames):");
        const string spiritHit = "0438CF99020600EFAD03D3860100100204000279AA980001000000C66583080100";
        static byte[] Wire(params string[] frames)
        {
            var wire = new List<byte>();
            foreach (string hex in frames)
            {
                byte[] body = Convert.FromHexString(hex);
                int length = body.Length + 4;
                while (length >= 0x80)
                {
                    wire.Add((byte)(length & 0x7f | 0x80));
                    length >>= 7;
                }

                wire.Add((byte)length);
                wire.AddRange(body);
            }

            return wire.ToArray();
        }

        using var source = new Aion2PacketCombatSource(Aion2Protocol.Load());
        var dir = (Aion2EntityDirectory)source.Entities;
        var aggregator = new LiveAggregator();
        byte[] first = Wire(spiritHit);
        source.Ingest(Segment(9900, first));
        aggregator.IngestEvents(source.Poll(false).Damage);
        bool unknownAtFirst = aggregator.Events.Count == 1 && aggregator.Events[0].SourceObjectId == 55023;

        dir.Register(24, "Boulenbouche");
        dir.NoteClass(24, "Spiritmaster");
        source.Ingest(Segment(9900 + (uint)first.Length, Wire(CanyonUruguguRoster, spiritHit)));
        var later = source.Poll(false).Damage;
        foreach ((int summon, int owner) in dir.DrainResolvedOwners())
        {
            aggregator.Reattribute(summon, owner);
        }

        aggregator.IngestEvents(later);
        bool his = later.Count == 1 && later[0].SourceObjectId == 24 && dir.SummonOwnerOf(55023) == 24;
        bool allHis = aggregator.Events.Count == 2 && aggregator.Events.All(ev => ev.SourceObjectId == 24);
        Console.WriteLine($"  -> first hit on the spirit itself: {unknownAtFirst}; the next is Boulenbouche's: {his}; both his in the end: {allHis}");
        return unknownAtFirst && his && allHis;
    }

    /// <summary>
    /// The boss that heals itself by what it takes (capture 2026-10-03 23:37, real frames in their
    /// order): a Drill Dart tick (189), its hit points 665,980, the tick of its own effect 160466011
    /// set off by the Ranger's Deadshot (122,788), the Deadshot itself (30,697), its hit points
    /// 758,071, a Rooting Eye (838). The 122,788 is the boss healing itself, not the Ranger's
    /// damage, and with it the HP check matches: 665,980 - 758,071 + 122,788 = 30,697 lost.
    /// </summary>
    private static bool RunAion2BossSelfHealScenario()
    {
        Console.WriteLine("[selftest] Aion 2 a boss healing itself by the hits it takes (real frames, 2026-10-03 23:37):");
        string[] frames =
        {
            "0538A2BC020AB4360D5699BE53BD012464D600",
            "008DA2BC020201007C290A0000000000",
            "0538A2BC020AB436175B849009A4BF0783C7D500",
            "0438A2BC023600B43683C7D500EE0280000118A1815301000000FA60E9EF0104FD17FD17FD17FD170100",
            "008DA2BC0202010037910B0000000000",
            "0438A2BC020600B436575FE100F002000001073E095801000000FA60C6060100",
        };

        using var source = new Aion2PacketCombatSource(Aion2Protocol.Load());
        var dir = (Aion2EntityDirectory)source.Entities;
        var events = new List<DamageEvent>();
        uint seq = 9900;
        DateTime at = new(2026, 10, 3, 21, 37, 10, DateTimeKind.Utc);
        foreach (string hex in frames)
        {
            byte[] body = Convert.FromHexString(hex);
            var wire = new List<byte>();
            int length = body.Length + 4;
            while (length >= 0x80)
            {
                wire.Add((byte)(length & 0x7f | 0x80));
                length >>= 7;
            }

            wire.Add((byte)length);
            wire.AddRange(body);
            source.Ingest(Segment(seq, wire.ToArray()) with { Timestamp = at });
            events.AddRange(source.Poll(false).Damage);
            seq += (uint)wire.Count;
            at = at.AddMilliseconds(50);
        }

        const int Boss = 40482, Ranger = 6964;
        bool heal = events.Any(e => e.IsHeal && e.SourceObjectId == Boss && e.TargetObjectId == Boss && e.Amount == 122_788);
        long rangerDamage = events.Where(e => !e.IsHeal && e.SourceObjectId == Ranger).Sum(e => e.Amount);
        var readings = dir.HitPoints.SamplesAround(Boss, DateTime.MinValue, DateTime.MaxValue).Select(s => (s.At, s.Hp)).ToList();
        HpCheckResult? check = HpCheck.Evaluate(readings, events.Where(e => e.TargetObjectId == Boss).ToList(), 869_128);
        bool matches = check is { Verdict: HpCheckVerdict.Match, Lost: 30_697, Counted: 30_697, Healed: 122_788 };
        Console.WriteLine($"  -> the 122,788 is the boss healing itself: {heal}; the Ranger's damage 189 + 30,697 + 838: {rangerDamage == 31_724}; HP check {check?.Ratio:P0}: {matches}");
        return heal && rangerDamage == 31_724 && matches;
    }

    /// <summary>
    /// Hits of skills the rDPS watchlist names as target debuffs are damage (real frames): a
    /// Cleric's Chain of Torment on the boss (2026-10-04 00:16, a critical 21,818) and a Templar's
    /// Taunt on the expedition boss (2026-10-02 11:36, 3,010). Both used to be dropped as buffs;
    /// with them the HP check of each fight reads 100.0 %.
    /// </summary>
    private static bool RunAion2DebuffHitsScenario()
    {
        Console.WriteLine("[selftest] Aion 2 hits of target-debuff skills are damage (real frames):");
        bool Decodes(string hex, int actor, int target, string skill, long amount)
        {
            using var source = new Aion2PacketCombatSource(Aion2Protocol.Load());
            byte[] body = Convert.FromHexString(hex);
            var wire = new List<byte>();
            int length = body.Length + 4;
            while (length >= 0x80)
            {
                wire.Add((byte)(length & 0x7f | 0x80));
                length >>= 7;
            }

            wire.Add((byte)length);
            wire.AddRange(body);
            source.Ingest(Segment(9900, wire.ToArray()));
            var hits = source.Poll(false).Damage;
            return hits.Count == 1 && !hits[0].IsHeal && hits[0].SourceObjectId == actor && hits[0].TargetObjectId == target
                && hits[0].Skill == skill && hits[0].Amount == amount;
        }

        bool chain = Decodes("04389D82021600F93EA07804014F038800018B1EBF6501000000DA65BAAA010100", 8057, 33053, "Chain of Torment", 21_818);
        bool taunt = Decodes("0438C5CE011600A829C0EFB8006A038000010BA73D4801000000D859C2170100", 5288, 26437, "Taunt", 3_010);
        Console.WriteLine($"  -> Chain of Torment 21,818 counted: {chain}; Taunt 3,010 counted: {taunt}");
        return chain && taunt;
    }

    /// <summary>
    /// Kills, missed and resisted hits and the block bits of a hit, from real frames of the dungeon recording of 2026-11-03 (character Nunzio). The kill notice names the victim, the
    /// skill that did it and the killer; most notices name no killer (nobody took the kill). A hit frame without a damage block that carries hit type 6 is a resisted effect, type 1 a miss.
    /// </summary>
    private static bool RunAion2KillsAvoidsScenario()
    {
        Console.WriteLine("[selftest] Aion 2 kills, misses, resists and block bits (real frames):");
        static byte[] Record(string hex)
        {
            byte[] body = Convert.FromHexString(hex);
            var wire = new List<byte>();
            int length = body.Length + 4;
            while (length >= 0x80)
            {
                wire.Add((byte)(length & 0x7f | 0x80));
                length >>= 7;
            }

            wire.Add((byte)length);
            wire.AddRange(body);
            return wire.ToArray();
        }

        using var source = new Aion2PacketCombatSource(Aion2Protocol.Load());
        var wireBytes = new List<byte>();
        foreach (string hex in new[]
        {
            "048DF00FCA791B00FDC503000000000000C29EB201000000000102",                                   // a player (2032) killed by monster 58109 with its skill 1800650
            "048DD5E403000000000000000000000000A40600000000",                                           // a monster (62037) that died: nobody took the kill
            "043898640001F2E602F68D1200010624743F0701000000904E01971BB7000100",                         // resist: monster 45938 hit 12824, hit type 6
            "0438C34E0000BED602B89912000301EB0B440701000000904E0100",                                   // miss: monster 43838 missed 10051, hit type 1
            "04388E0C0600BED6029099120004021000024BFC430701000000904EF2020100",                         // monster 43838 hit 1550, bit 0x10 (iron wall)
            "0438FC720600F4F301829812000302420000D392430701000000904E010100",                           // monster 31220 hit 14716, bits 0x42 (parry and perfect block)
        })
        {
            wireBytes.AddRange(Record(hex));
        }

        source.Ingest(Segment(9000, wireBytes.ToArray()));
        CombatBatch batch = source.Poll(false);
        KillEvent withKiller = batch.Kills.FirstOrDefault(k => k.VictimObjectId == 2032);
        KillEvent without = batch.Kills.FirstOrDefault(k => k.VictimObjectId == 62037);
        bool kills = batch.Kills.Count == 2 && withKiller.KillerObjectId == 58109 && withKiller.SkillId == 1_800_650 && without.KillerObjectId is null && without.SkillId == 0;
        AvoidEvent resist = batch.Avoids.FirstOrDefault(a => a.Kind == AvoidKind.Resist);
        AvoidEvent miss = batch.Avoids.FirstOrDefault(a => a.Kind == AvoidKind.Miss);
        bool avoids = batch.Avoids.Count == 2 && resist.SourceObjectId == 45938 && resist.TargetObjectId == 12824 && miss.SourceObjectId == 43838 && miss.TargetObjectId == 10051;
        DamageEvent iron = batch.Damage.FirstOrDefault(e => e.TargetObjectId == 1550);
        DamageEvent block = batch.Damage.FirstOrDefault(e => e.TargetObjectId == 14716);
        bool bits = iron.Kinds is { } k1 && (k1 & HitKinds.IronWall) != 0 && (k1 & HitKinds.PerfectBlock) == 0
            && block.Kinds is { } k2 && (k2 & HitKinds.PerfectBlock) != 0 && (k2 & HitKinds.Parry) != 0 && (k2 & HitKinds.IronWall) == 0;
        Console.WriteLine($"  -> a kill notice gives victim, killing skill and killer (none when nobody took it): {kills}");
        Console.WriteLine($"  -> a resisted effect and a missed hit are avoid events of the attacker against its target: {avoids}");
        Console.WriteLine($"  -> iron wall and perfect block are read from the bit set of a hit: {bits}");
        return kills && avoids && bits;
    }

    /// <summary>Name, guild and local-player frames from real captures: the "player seen" frame
    /// (0x048d, your own entry from the 20:16 session) and the party roster + nickname frames (the
    /// 23:02 instance run; nickname frames are the real prefix of the frame, cut after the name).</summary>
    private static bool RunAion2NamesScenario()
    {
        Console.WriteLine("[selftest] Aion 2 names, guild and local player (real frames):");
        static byte[] Record(string hex)
        {
            byte[] body = Convert.FromHexString(hex);
            var wire = new List<byte>();
            int length = body.Length + 4;
            while (length >= 0x80)
            {
                wire.Add((byte)(length & 0x7f | 0x80));
                length >>= 7;
            }

            wire.Add((byte)length);
            wire.AddRange(body);
            return wire.ToArray();
        }

        Aion2Protocol protocol = Aion2Protocol.Load();

        // 1) Open world: one "player seen" frame names the combat id 1086 and its guild.
        using var world = new Aion2PacketCombatSource(protocol);
        world.Ingest(Segment(100, Record("048d8484030e4ea800be081805044161687a08416b617473756b69010000000000000100")));
        var worldEntities = (Aion2EntityDirectory)world.Entities;
        bool seenNamed = worldEntities.NameFor(1086) == "Aahz" && worldEntities.GuildOf(1086) == "Akatsuki";

        // 2) Configured own name marks the local player without any party.
        worldEntities.SetConfiguredLocalName("Aahz");
        bool configuredLocal = worldEntities.IsLocalPlayer(1086) && !worldEntities.IsLocalPlayer(1087);

        // 3) Party: roster lists five names; four members get nickname frames, the fifth - the
        //    local player, who casts Gladiator skills - is the one left over.
        using var party = new Aion2PacketCombatSource(protocol);
        const string rosterHex = "02971c590000134573206765687420736f666f7274206c6f732e05cb2709000003ae2e030000001805ff0103051e01ae2e0300000018050950656e63696c676f6e120000001e000000c40100001805d810048b5800000000000000210000000000000001011e02353b030000001805044161687a060000001e000000b10100001805d81004e25600000000000000570000000000000001011e03434a0300000018050a426f6168616e636f6f6b1e0000001e000000a10100001805d81004a44e00000000000000200000000000000001011e042b3003000000180509436172616d656c6c79220000001e00000070010000011805d810040749000000000000001c00000000000000010100050000000000000000000000000000000000000000000400000000000000000000000004";
        string[] nicknameHex =
        {
            "4536ea1b17b0a001070950656e63696c676f6e12000000",           // 3562 Pencilgon
            "4536b81c1730a001070a426f6168616e636f6f6b1e000000",         // 3640 Boahancook
            "4536e11b17b0a0010709436172616d656c6c7922000000",           // 3553 Caramelly (same layout, built like the two above)
        };
        var wire = new List<byte>(Record(rosterHex));
        foreach (string hex in nicknameHex)
        {
            wire.AddRange(Record(hex));
        }

        // The local player's own Gladiator hit (real frame, actor id 1086), so a known player
        // without a nickname frame exists.
        wire.AddRange(Record("04388484030600be08fe26a8004f02000002433baf4101000000ba4ffd020100"));
        party.Ingest(Segment(5000, wire.ToArray()));
        var partyEntities = (Aion2EntityDirectory)party.Entities;
        bool othersNamed = partyEntities.NameFor(3562) == "Pencilgon" && partyEntities.NameFor(3640) == "Boahancook" && partyEntities.NameFor(3553) == "Caramelly";
        bool localFromRoster = partyEntities.LocalPlayerId == 1086 && partyEntities.NameFor(1086) == "Aahz";
        // Shown, but not saved as the own name: only the own character record is trusted for that
        // (a leftover guess once saved a team mate's name once the roster was read on every server).
        bool learned = partyEntities.LearnedLocalName is null;

        Console.WriteLine($"  -> player-seen frame names the id and its guild (Aahz / Akatsuki): {seenNamed}");
        Console.WriteLine($"  -> the configured character name marks the local player: {configuredLocal}");
        Console.WriteLine($"  -> nickname frames name the other members: {othersNamed}");
        Console.WriteLine($"  -> the roster's leftover name is the local player's (Aahz), shown but not saved: {localFromRoster && learned}");
        return seenNamed && configuredLocal && othersNamed && localFromRoster && learned;
    }

    /// <summary>A capture that starts in the middle of a connection begins in the middle of a frame.
    /// The reassembler must find the next real frame boundary and decode from there on, instead of
    /// locking onto a bogus length and swallowing the rest (what a mid-session meter start did).</summary>
    private static bool RunAion2MidStreamScenario()
    {
        Console.WriteLine("[selftest] Aion 2 capture starting mid-connection:");
        string[] bodies =
        {
            "04388484030600be08fe26a8004f02000002433baf4101000000ba4ffd020100",
            "04388484032600be08fe26a8005703000002433baf4101000000ba4fcc0401020100",
            "04388484032600be080e4ea8004b02000002837dbe4101000000ba4fb00301010100",
            "0438be080400be0857fcb2004a020792ea4501000000ba4f410100",
        };
        var wire = new List<byte>();
        for (int round = 0; round < 6; round++)
        {
            foreach (string hex in bodies)
            {
                byte[] body = Convert.FromHexString(hex);
                int length = body.Length + 4;
                while (length >= 0x80)
                {
                    wire.Add((byte)(length & 0x7f | 0x80));
                    length >>= 7;
                }

                wire.Add((byte)length);
                wire.AddRange(body);
            }
        }

        Aion2Protocol protocol = Aion2Protocol.Load();
        int total = 24;
        var results = new List<(int Cut, int Events)>();
        foreach (int cut in new[] { 0, 3, 11, 25, 40 })
        {
            using var source = new Aion2PacketCombatSource(protocol);
            source.Ingest(Segment(7000, wire.Skip(cut).ToArray()));
            results.Add((cut, source.Poll(false).Damage.Count));
        }

        // From offset 0 everything decodes; from any cut the first frame is damaged, then sync
        // needs three frames in a row, so at most a few of the 24 may be lost - never most of them.
        bool clean = results[0].Events == total;
        bool recovers = results.Skip(1).All(r => r.Events >= total - 6);
        Console.WriteLine($"  -> decoded frames by cut offset (of {total}): {string.Join(", ", results.Select(r => $"{r.Cut}:{r.Events}"))}");
        Console.WriteLine($"  -> whole stream decodes / a mid-stream start loses at most the first few frames: {clean && recovers}");
        return clean && recovers;
    }

    /// <summary>The local player's own record (opcode 0x3336) from the 2026-10-01 capture: the real
    /// head (combat id, name, class, level) and the real item block, with the long middle section
    /// cut out. Level 33 and the eleven items match what the game showed.</summary>
    private static bool RunAion2CharacterScenario()
    {
        Console.WriteLine("[selftest] Aion 2 character record (name, level, equipment, local player):");
        byte[] body = Convert.FromHexString("3336cb025fa1c12837044161687a18050600000001210000000000000000000000b6ec460f8ac1900600010000000000000000000000000003000000000000000000000000990eb788890c000200000000000000000000000000030000000000000000000000000e570f8b0c00030000000000000000000000000003000000000000000000000000dd0e777b860c000400000000000000000000000000030000000000000000000000000e1702880c00050000000000000000000000000003000000000000000000000000dd0efe958c0c000600000000000000000000000000030000000000000000000000000e961c8e0c00070000000000000000000000000003000000000000000000000000dd0e36a38f0c000800000000000000000000000000030000000000000000000000000e7e5c7c1200090000000000000000000000000003000000000000000000000000dd0e2e0a7e12000a00000000000000000000000000030000000000000000000000000e2c0a7e12000b0000000000000000000000000003000000000000000000000000dd0e0000000000");
        var wire = new List<byte>();
        int length = body.Length + 4;
        while (length >= 0x80)
        {
            wire.Add((byte)(length & 0x7f | 0x80));
            length >>= 7;
        }

        wire.Add((byte)length);
        wire.AddRange(body);

        Aion2Protocol protocol = Aion2Protocol.Load();
        using var source = new Aion2PacketCombatSource(protocol);
        source.Ingest(Segment(300, wire.ToArray()));
        var entities = (Aion2EntityDirectory)source.Entities;
        Aion2CharacterInfo? character = entities.LocalCharacter;

        bool header = character is { Name: "Aahz", Level: 33, ClassCode: 6, CombatId: 331 };
        var names = character?.Equipment.Select(e => Aion2ItemCatalog.Find(e.ItemId)?.Name).ToList() ?? new List<string?>();
        bool gear = character?.Equipment.Count == 11 && names[0] == "Wind Breeze Greatsword" && names[1] == "Faith Helm" && names[10] == "Facade Earrings";
        bool local = entities.LocalPlayerId == 331 && entities.IsLocalPlayer(331) && entities.NameFor(331) == "Aahz";
        Console.WriteLine($"  -> name Aahz, class code 6, level 33, combat id 331: {header}");
        Console.WriteLine($"  -> eleven items, first Wind Breeze Greatsword, last Facade Earrings: {gear}");
        Console.WriteLine($"  -> the record makes id 331 the local player, named Aahz: {local}");
        return header && gear && local;
    }

    /// <summary>Attributes (0x4936), wing + skin (own 0x3336 record) and the summoned pet (0x0090) of the own character, in the layouts
    /// seen for Aahz in the recording of 2026-10-10 (synthetic frames: only the verified parts are real).</summary>
    private static bool RunAion2OwnProfileExtrasScenario()
    {
        Console.WriteLine("[selftest] Aion 2 own attributes, wing and active pet:");
        static byte[] Wire(byte[] body)
        {
            var wire = new List<byte>();
            int length = body.Length + 4;
            while (length >= 0x80)
            {
                wire.Add((byte)(length & 0x7f | 0x80));
                length >>= 7;
            }

            wire.Add((byte)length);
            wire.AddRange(body);
            return wire.ToArray();
        }

        static byte[] U32(uint v) => BitConverter.GetBytes(v);
        string character = "3336cb025fa1c12837044161687a18050600000001210000000000000000000000b6ec460f8ac1900600010000000000000000000000000003000000000000000000000000990eb788890c000200000000000000000000000000030000000000000000000000000e570f8b0c00030000000000000000000000000003000000000000000000000000dd0e777b860c000400000000000000000000000000030000000000000000000000000e1702880c00050000000000000000000000000003000000000000000000000000dd0efe958c0c000600000000000000000000000000030000000000000000000000000e961c8e0c00070000000000000000000000000003000000000000000000000000dd0e36a38f0c000800000000000000000000000000030000000000000000000000000e7e5c7c1200090000000000000000000000000003000000000000000000000000dd0e2e0a7e12000a00000000000000000000000000030000000000000000000000000e2c0a7e12000b0000000000000000000000000003000000000000000000000000dd0e";
        byte[] Record(uint wing, uint? skin, bool extra, byte faction = 1) => Convert.FromHexString(character)
            .Concat(new byte[] { 0, 0, 0, 0 })
            .Concat(Convert.FromHexString("a0860100a0860100")).Concat(U32(0x30d40)).Concat(U32(0x30d40))
            .Concat(extra ? new byte[] { faction, 0, 0, 0, faction } : new byte[] { faction })
            .Concat(U32(wing)).Concat(skin is uint k ? U32(k) : Array.Empty<byte>()).Concat(U32(13050017)).ToArray();

        // Aahz: wing 30500200 + skin 30400400
        using var a = new Aion2PacketCombatSource(Aion2Protocol.Load());
        byte[] first = Wire(Record(30500200, 30400400, false));
        a.Ingest(Segment(500, first));
        var da = (Aion2EntityDirectory)a.Entities;
        bool aahz = da.LocalWing is { WingId: 30500200, SkinId: 30400400 };

        // Chumley: no skin, the title follows the wing directly; and the "01 00 00 00 01" variant
        using var b = new Aion2PacketCombatSource(Aion2Protocol.Load());
        b.Ingest(Segment(500, Wire(Record(30200600, null, true))));
        bool chumley = ((Aion2EntityDirectory)b.Entities).LocalWing is { WingId: 30200600, SkinId: 0 };

        // Kijin (Asmodian, 20 October 2026): the marker byte is 2, wing 40200100 and a wing-type skin 40201500; the Elyos skin 30201500 is read too
        using var asmo = new Aion2PacketCombatSource(Aion2Protocol.Load());
        asmo.Ingest(Segment(500, Wire(Record(40200100, 40201500, false, 2))));
        using var asmoExtra = new Aion2PacketCombatSource(Aion2Protocol.Load());
        asmoExtra.Ingest(Segment(500, Wire(Record(40500200, null, true, 2))));
        using var elyosWingSkin = new Aion2PacketCombatSource(Aion2Protocol.Load());
        elyosWingSkin.Ingest(Segment(500, Wire(Record(30200101, 30201500, false))));
        bool asmodian = ((Aion2EntityDirectory)asmo.Entities).LocalWing is { WingId: 40200100, SkinId: 40201500 }
            && ((Aion2EntityDirectory)asmoExtra.Entities).LocalWing is { WingId: 40500200, SkinId: 0 }
            && ((Aion2EntityDirectory)elyosWingSkin.Entities).LocalWing is { WingId: 30200101, SkinId: 30201500 };

        // Layout mismatch: nothing instead of garbage
        using var c = new Aion2PacketCombatSource(Aion2Protocol.Load());
        c.Ingest(Segment(500, Wire(Record(0x70000000, null, false))));
        bool garbage = ((Aion2EntityDirectory)c.Entities).LocalWing is null;

        // Stats frame: Aahz's table (id 3 missing = 0), plus an id outside 1..17 that must be dropped
        var stats = new List<byte> { 0x49, 0x36, 0, 0, 16 };
        foreach (var (id, value) in new[] { (1, 10), (2, 19), (4, 23), (5, 67), (6, 8), (7, 50), (8, 51), (9, 27), (10, 21), (11, 53), (13, 6), (14, 38), (15, 17), (16, 32), (17, 38), (132, 45) })
        {
            stats.AddRange(BitConverter.GetBytes((ushort)id));
            stats.AddRange(BitConverter.GetBytes(value));
        }

        stats.AddRange(new byte[8]);
        byte[] statsWire = Wire(stats.ToArray());
        a.Ingest(Segment((uint)(500 + first.Length), statsWire));
        var attrs = da.LocalAttributes;
        bool attributes = attrs is not null && attrs.Count == 17 && attrs[1] == 10 && attrs[3] == 0 && attrs[5] == 67 && attrs[12] == 0 && attrs[17] == 38 && !attrs.ContainsKey(132);

        // Pet list: header = summoned pet 1124, entry (1124, 1124, level 3)
        var pets = new List<byte> { 0x00, 0x90 };
        pets.AddRange(U32(1124));
        pets.Add(1);
        pets.AddRange(U32(1124));
        pets.AddRange(U32(1124));
        pets.AddRange(U32(3));
        pets.Add(0);
        a.Ingest(Segment((uint)(500 + first.Length + statsWire.Length), Wire(pets.ToArray())));
        bool pet = da.LocalActivePet == 1124 && da.LocalPetStates.Any(p => p.PetId == 1124 && p.Level == 3);

        // Persisted per character and restored
        var saved = da.ToSaved();
        var next = new Aion2EntityDirectory();
        if (saved is not null)
        {
            next.RestoreFrom(saved);
        }

        bool restored = next.LocalWing is { WingId: 30500200, SkinId: 30400400 } && next.LocalActivePet == 1124 && next.LocalAttributes is { } r && r[5] == 67;

        Console.WriteLine($"  -> Aahz: wing 30500200, skin 30400400: {aahz}");
        Console.WriteLine($"  -> Chumley: wing 30200600 without skin (both record variants): {chumley}");
        Console.WriteLine($"  -> Asmodian wing 40200100 + skin 40201500 (marker byte 2), Elyos wing-type skin: {asmodian}");
        Console.WriteLine($"  -> an implausible wing id yields nothing: {garbage}");
        Console.WriteLine($"  -> stats frame: ids 1..17 only, missing Intelligence = 0: {attributes}");
        Console.WriteLine($"  -> pet list header = active pet 1124, level 3: {pet}");
        Console.WriteLine($"  -> all three survive a restart: {restored}");

        // Names, grade and icon of Aahz's wing and skin (assets/aion2/wings) and the pet's picture
        var wingInfo = Aion2Wings.Find(30500200, "en");
        var wingDe = Aion2Wings.Find(30500200, "de");
        var skinInfo = Aion2Wings.Find(30400400, "en");
        var skinDe = Aion2Wings.Find(30400400, "de");
        bool lookups = wingInfo is { Name: "Ancient Aullaeu Wings", Grade: "Unique", IconPath: not null }
            && wingInfo.IconPath.EndsWith("Icon_WingE_002.png", StringComparison.Ordinal)
            && wingDe?.Name == "Fl\u00fcgel des uralten Aulaus"
            && skinInfo?.Name == "Blue Wave Wings" && skinDe?.Name == "Blauwellenfl\u00fcgel"
            && Aion2Wings.Find(1, "en") is null
            && Aion2Pets.PetIconPath(1124) is not null;
        Console.WriteLine($"  -> wing/skin lookup (names en/de, grade, icon) and pet picture: {lookups}");
        return aahz && chumley && asmodian && garbage && attributes && pet && restored && lookups;
    }

    /// <summary>The two login lists from the 2026-10-01 relog: equipment (three real item entries -
    /// Noble Belt +4, Revelation Amulet +3 and the plain Faith Helm, exactly as the in-game window
    /// showed them) and the complete real skill list with its levels.</summary>
    private static bool RunAion2LoginListsScenario()
    {
        Console.WriteLine("[selftest] Aion 2 login lists (equipment with enchant, skill levels):");
        static byte[] Record(string hex)
        {
            byte[] body = Convert.FromHexString(hex);
            var wire = new List<byte>();
            int length = body.Length + 4;
            while (length >= 0x80)
            {
                wire.Add((byte)(length & 0x7f | 0x80));
                length >>= 7;
            }

            wire.Add((byte)length);
            wire.AddRange(body);
            return wire.ToArray();
        }

        Aion2Protocol protocol = Aion2Protocol.Load();
        using var source = new Aion2PacketCombatSource(protocol);
        var wire = new List<byte>(Record("1156ae00006000005174d40c01000000000000000b110000000000000000000000000004000000000000000000000000001100000011000000000000000000000300000000000000000000000000000000000000000159cba80000a1000001188a1201000000000000000b16000000000000000000000000030000000000000000000000000027000000160000000000000000000003000000000000000000000000000000000000000001147eb90000a90000b788890c01000000000000000b03000000000000000000000000000000000000000000000000000021000000000303000000000000000000000000000000000000000000353b0300000018050103000000000000000000000000000129009400000001290000000000029098b30001704ab30001029098b30000704ab30000000000015503"));
        wire.AddRange(Record("00513f01eb0300000101000000000000000000012d010000010100000000000000000001e9030000010100000000000000000001ea030000010100000000000000000001ec030000010100000000000000000001109ca800010100000000000000000001ed0300000101000000000000000000010075a8000c0c0000000000000000000160d0ab00040400000000000000000001ee030000010100000000000000000001d490ae000c0c000000000000000000015476a8000c0c000000000000000000015200a8000c0a02000000000000000001d070aa000c0a020000000000000000016023b300010100000000000000000001ef030000010100000000000000000001f0030000010100000000000000000001f10300000101000000000000000000016041ae000c0c0000000000000000000127a5ad000101000000000000000000014d0400000101000000000000000000016a5fa9000806020000000000000000014e040000010100000000000000000001b1040000010100000000000000000001b20400000101000000000000000000019045ac00010100000000000000000001b30400000101000000000000000000010ebfaa00090801000000000000000001401f000001010000000000000000000177230000010100000000000000000001c00db4000303000000000000000000056ac54a00010100000000000000000003017cc54a00010100000000000000000001e241ae000c0c00000000000000000001c0d8a70001010000000000000000000150a9ab0005050000000000000000000124d9a70001010000000000000000000120c3a800010100000000000000000001f0beaa00090801000000000000000001605fa900080602000000000000000001f570aa0001010000000000000000000100e6aa00010100000000000000000001a06cac00010100000000000000000001c56cac0001010000000000000000000130aeb20001010000000000000000000140d5b200010100000000000000000001b0e6b300010100000000000000000001801eac000707000000000000000000010057ad0007070000000000000000000130ccad00060600000000000000000001a0bfb300060600000000000000000001d0ffa7000c0a02000000000000000001e026a8000c0a02000000000000000001f04da8000c0c000000000000000000012472aa000c0a020000000000000000013428a8000c0a020000000000000000018071b3000605000001000000000000019098b300020100000100000000000001704ab30008070000010000000000000150fcb2000b0a00000100000000000001444fa8000c0c000000000000000000015aa9ab000505000000000000000000013accad000606000000000000000000"));
        wire.AddRange(Record("26e2030b0000001121ae0100d1ad0100d2ad0100d3ad0100e2ad0100f0ad0100f1ad0100ffad01000eae01000fae010010ae010011ae010012ae010030ae010031ae010032ae010033ae01000c0000000b31d50100e8d40100e9d40100ead40100ebd40100f7d4010005d5010006d5010014d5010023d5010032d501000d0000001041fc010032fc010033fc010034fc010035fc010036fc010037fc010046fc01004cfc01004dfc01004efc01004ffc010050fc01005bfc01006afc01006bfc0100"));
        source.Ingest(Segment(400, wire.ToArray()));
        var entities = (Aion2EntityDirectory)source.Entities;

        var gear = entities.LocalEquipment.ToDictionary(i => Aion2ItemCatalog.Find(i.ItemId)?.Name ?? "?", i => i.Enchant);
        bool equipment = gear.Count == 3 && gear.GetValueOrDefault("Noble Belt") == 4 && gear.GetValueOrDefault("Revelation Amulet") == 3 && gear.GetValueOrDefault("Faith Helm") == 0;

        var skills = entities.LocalSkills.ToDictionary(k => k.SkillId, k => k);
        bool skillLevels = skills.Count >= 40
            && skills[11010000] is { Level: 12, BaseLevel: 10 }      // Rending Blow 10+2
            && skills[11030000] is { Level: 12, BaseLevel: 12 }      // Rupture Strike
            && skills[11730000] is { Level: 11, BaseLevel: 10 }      // Blood Absorption 10+1
            && skills[11100000] is { Level: 8, BaseLevel: 6 }        // Ruinous Blow 6+2
            && skills[11390000] is { Level: 6, BaseLevel: 6 };       // Rage Burst
        var boards = entities.LocalDaevanion.ToDictionary(x => x.BoardId, x => Aion2DaevanionCatalog.Summarize(x.BoardId, x.NodeIds));
        bool daevanion = boards.Count == 3
            && boards[11] is { Name: "Nezekan", ActiveNodes: 16 } n11 && n11.SkillBonuses.GetValueOrDefault(11010000) == 1      // Rending Blow +1
            && boards[12] is { Name: "Zikel", ActiveNodes: 10 } n12 && n12.SkillBonuses.GetValueOrDefault(11190000) == 1       // Leaping Slam +1
            && boards[13] is { Name: "Vaizel", ActiveNodes: 15 } n13 && n13.SkillBonuses.GetValueOrDefault(11010000) == 1 && n13.SkillBonuses.GetValueOrDefault(11100000) == 1       // Rending Blow and Ruinous Blow +1 again
            // the bonus levels of the skill list are what the boards add up to (the node table of the game, 2026-10-21): Rending Blow 10+2 = Nezekan + Vaizel, Ruinous Blow 6+2 = Zikel + Vaizel
            && skills[11010000].Level - skills[11010000].BaseLevel == boards.Values.Sum(b => b.SkillBonuses.GetValueOrDefault(11010000))
            && skills[11100000].Level - skills[11100000].BaseLevel == boards.Values.Sum(b => b.SkillBonuses.GetValueOrDefault(11100000));
        Console.WriteLine($"  -> Daevanion: Nezekan 16 / Zikel 10 / Vaizel 15 activated nodes, skill bonuses match the skill list's bonus levels: {daevanion}");
        Console.WriteLine($"  -> belt +4, amulet +3, plain helm +0 (and nothing invented elsewhere): {equipment}");
        Console.WriteLine($"  -> {skills.Count} skills with total/base level (Rending Blow 12 = 10+2, Blood Absorption 11 = 10+1 ...): {skillLevels}");
        return equipment && skillLevels && daevanion;
    }

    /// <summary>The part of an equipment entry behind the enchant level, from real frames of 2026-10-09 and checked
    /// against the in-game tooltips of that day: Aahz' own Aulamus' Earrings (login list; stones Block, Angriffskraft,
    /// Zusatzausweichen, Verteidigung; rolled MP 96, MP regeneration 23, Angriffskraft 24, Ausweichen 24) and, in the
    /// character window of another player, an Enraged Kromede Earring (stones Kritischer Treffer, Verteidigung,
    /// Kritischer Treffer in white, MP; rolled LP 213, MP regeneration 27, Block 31) plus an Aulamus' Earring.</summary>
    private static bool RunAion2ItemDetailsScenario()
    {
        Console.WriteLine("[selftest] Aion 2 mana stones and rolled stats of equipment entries:");
        static byte[] Record(string hex)
        {
            byte[] body = Convert.FromHexString(hex);
            var wire = new List<byte>();
            int length = body.Length + 4;
            while (length >= 0x80)
            {
                wire.Add((byte)(length & 0x7f | 0x80));
                length >>= 7;
            }

            wire.Add((byte)length);
            wire.AddRange(body);
            return wire.ToArray();
        }

        Aion2Protocol protocol = Aion2Protocol.Load();
        using var source = new Aion2PacketCombatSource(protocol);
        const string ownEarring = "24bc7d1201000000000000000b0b0000000000000000000000000a00000000000000000000000000580000000b04c17acd1fff0002c17acd1f3d0102c17acd1f740002c17acd1f330102353b03000000180501030000000000000000000000000004c70060000000c800170000003d011800000038011800000004c70000000000c800000000003d0100000000380100000000000000000001580e110000310000";
        const string kromede = "25bc7d120000000000000000000a00000000000000000000000000670000000b04c17acd1f800002c17acd1f330102c17acd1f800001c17acd1fc70002ae2603000000180501030000000000000000000000000003c100d5000000c8001b000000ff001f000000000140d5b20001000000000add1bfb020039";
        const string aulamusSeen = "24bc7d120000000000000000000a00000000000000000000000000570000000c04c37acd1f800002c37acd1f680002c37acd1f850002c37acd1fc10001ae2603000000180501030000000000000000000000000004c7005c0000002a01225c000085002f0000008000200000000000000000000bdd1bfb0200";
        string name = Convert.ToHexString("Testspieler"u8.ToArray());
        byte[] equipmentRecord = Record("1156" + ownEarring + "8273900601000000000000000b0100000000000000000000000010000000009001000000000000006200000000010401e9ab1f3d010101e9ab1f80000201e9ab1fc1000101e9ab1f680001353b0300000018050303c06930010000000000000000000205001a0000001a012c040000020500000000001a010000000002d070aa000160d0ab000102d070aa000060d0ab000000000001b360110000390000" + "2438db0601000000000000000b020000000000000000000000000a00000000000000000000000000590000000204d9c5ab1f840003d9c5ab1f850001d9c5ab1f3a0001d9c5ab1f7d0001353b0300000018050103c2693001000000000000000000031a01fa020000050011000000ff002a000000031a0100000000050000000000ff000000000001d0ffa7000101d0ffa70000000000013d4d120000210000");
        source.Ingest(Segment(500, equipmentRecord));
        source.Ingest(Segment((uint)(500 + equipmentRecord.Length), Record("5036000007" + "0b" + name + "0600000001022d000000000000004c0900001805e80c30000000000000000000000000000000020000000000000000000000000000001a" + kromede + aulamusSeen)));
        var entities = (Aion2EntityDirectory)source.Entities;

        string Stones(Aion2EquippedItem? i) => string.Join(" ", i?.Stones?.Select(k => $"{k.StatId}/{k.Tier}") ?? Array.Empty<string>());
        string Stats(Aion2EquippedItem? i) => string.Join(" ", i?.Stats?.Select(k => $"{k.StatId}={k.Value}") ?? Array.Empty<string>());

        Aion2EquippedItem? own = entities.LocalEquipment.FirstOrDefault(i => i.SlotIndex == 11);
        bool ownOk = own is { Enchant: 10 } && Stones(own) == "255/2 317/2 116/2 307/2" && Stats(own) == "199=96 200=23 317=24 312=24";
        Aion2InspectedPlayer? seen = entities.InspectedPlayers().FirstOrDefault(p => p.Name == "Testspieler");
        Aion2EquippedItem? krom = seen?.Gear.FirstOrDefault(i => i.SlotIndex == 11);
        Aion2EquippedItem? aul = seen?.Gear.FirstOrDefault(i => i.SlotIndex == 12);
        bool kromOk = krom is { Enchant: 10 } && Stones(krom) == "128/2 307/2 128/1 199/2" && Stats(krom) == "193=213 200=27 255=31";
        bool aulOk = aul is { Enchant: 10 } && Stones(aul) == "128/2 104/2 133/2 193/1" && Stats(aul) == "199=92 298=23586 133=47 128=32";
        Console.WriteLine($"  -> own Aulamus' Earrings: four stones (Block, Angriffskraft, Zusatzausweichen, Verteidigung), MP 96 / MP-Regeneration 23 / Angriffskraft 24 / Ausweichen 24: {ownOk}");
        Console.WriteLine($"  -> inspected Kromede Earrings: stones Kritischer Treffer, Verteidigung, Kritischer Treffer (white), MP; LP 213, MP-Regeneration 27, Block 31: {kromOk}");
        Console.WriteLine($"  -> inspected Aulamus' Earrings on slot 12 with its own stones and stats: {aulOk}");

        // the file on disk: an entry saved by an older meter (no stones) still loads, a new one keeps them
        var oldEntry = JsonSerializer.Deserialize<Aion2SavedCharacter.SavedItem>("""{"Slot":1,"ItemId":5,"Enchant":2}""");
        var newEntry = JsonSerializer.Deserialize<Aion2SavedCharacter.SavedItem>(JsonSerializer.Serialize(new Aion2SavedCharacter.SavedItem(11, 310230052, 10, own?.Stones, own?.Stats)));
        Aion2EquippedItem? weapon = entities.LocalEquipment.FirstOrDefault(i => i.SlotIndex == 1);
        Aion2EquippedItem? guard = entities.LocalEquipment.FirstOrDefault(i => i.SlotIndex == 2);
        // Aahz' Aulamus' Greatsword: stones Angriffskraft, Kritischer Treffer (green), LP, Zusatzpräzision; rolled Präzision 26 and
        // Kampftempo 10,68 %; Abwärtsschlag and Schockaufhebung +1; godstone 19950016 (Aulvicars Zauber). Vakron Guard: Rathmans Gier, Zerreißender Schlag +1.
        bool weaponOk = Stones(weapon) == "317/1 128/2 193/1 104/1" && Stats(weapon) == "5=26 282=1068" && weapon!.GodstoneId == 19950016
            && string.Join(" ", weapon.SkillBonuses!.Select(k => $"{k.SkillId}+{k.Level}")) == "11170000+1 11260000+1";
        bool guardOk = Stats(guard) == "282=762 5=17 255=42" && guard!.GodstoneId == 19950018 && guard.SkillBonuses!.Count == 1 && guard.SkillBonuses[0] is { SkillId: 11010000, Level: 1 }
            && ownOk && own!.GodstoneId == 0 && own.SkillBonuses!.Count == 0;
        Console.WriteLine($"  -> greatsword with godstone Aulvicars Zauber, Praezision 26, Kampftempo 10,68 %, two skill bonuses: {weaponOk}");
        Console.WriteLine($"  -> Vakron Guard with godstone Rathmans Gier and Zerreissender Schlag +1; pieces without them carry none: {guardOk}");
        bool disk = oldEntry is { Enchant: 2, Stones: null, Stats: null } && newEntry is { Slot: 11 } && Stones(new Aion2EquippedItem(11, 1, 10, newEntry.Stones)) == "255/2 317/2 116/2 307/2"
            && newEntry.Stats?.Count == 4 && newEntry.Stats[0] is { StatId: 199, Value: 96 };
        Console.WriteLine($"  -> saved with the character file and read back (and an older entry without stones still loads): {disk}");

        // a looked-at player keeps his faction, server and "uploaded" mark on disk; a window saved by an older meter has none of them
        var withOrigin = seen! with { Faction = "Asmodian", ServerId = 2315 };
        var readBack = JsonSerializer.Deserialize<Aion2InspectedPlayer>(JsonSerializer.Serialize(withOrigin));
        var plain = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(JsonSerializer.Serialize(withOrigin))!;
        plain.Remove("Faction");
        plain.Remove("ServerId");
        plain.Remove("UploadedAt");
        var fromOlder = JsonSerializer.Deserialize<Aion2InspectedPlayer>(JsonSerializer.Serialize(plain));
        entities.MarkInspectedUploaded("Testspieler", seen.ReceivedAt);
        bool originOk = readBack is { Faction: "Asmodian", ServerId: 2315 } && fromOlder is { Name: "Testspieler", Faction: null, ServerId: null, UploadedAt: null }
            && entities.InspectedPlayers().First(p => p.Name == "Testspieler").UploadedAt is not null;
        Console.WriteLine($"  -> a looked-at player keeps faction, server and the uploaded mark on disk; an older file without them still loads; marking sticks: {originOk}");
        return ownOk && kromOk && aulOk && disk && weaponOk && guardOk && originOk;
    }

    /// <summary>The arcana of the login list, cut out of the real frame 0x1156 of 2026-10-26 (Aahz) and checked against the five in-game
    /// windows of that day: Kompass of Vigor +2 with 600 of 12.000 experience, god stat Vaizel 22, skill bonuses Klingenraserei +1,
    /// Schockaufhebung +2, Zerreissender Schlag +1, Zerschmetternde Welle +2 (the piece's own level and the rolled extra added up); Spiegel of
    /// Vigor +2 with 3.800, Kaisinel 22, Toedliche Eruption +1, Erfahrener Konterangriff +3, Schocktreffer +1, Schwaechenanalyse +1.</summary>
    private static bool RunAion2ArcanaScenario()
    {
        Console.WriteLine("[selftest] Aion 2 arcana details (experience, god stat, skill bonuses):");
        byte[] body = Convert.FromHexString("1156" + "91a74c3001000000000000000b2b000000000000000000000000000258020000000000000000000000520000002b000000000000000000000300000000000000000000000001080016000000000004801eac000160d0ab0001d0ffa70001109ca8000104801eac000060d0ab0001d0ffa70000109ca80001000000014478130000a2" + "d1b44f3001000000000000000b2d00000000000000000000000002d80e0000000000000000000000520000002d000000000000000000000300000000000000000000000001090016000000000004c00db40001a0bfb300018071b300016023b3000104c00db40000a0bfb300028071b300006023b30000000000014571030000a900");
        var wire = new List<byte>();
        int length = body.Length + 4;
        while (length >= 0x80)
        {
            wire.Add((byte)(length & 0x7f | 0x80));
            length >>= 7;
        }

        wire.Add((byte)length);
        wire.AddRange(body);
        using var source = new Aion2PacketCombatSource(Aion2Protocol.Load());
        source.Ingest(Segment(500, wire.ToArray()));
        var entities = (Aion2EntityDirectory)source.Entities;
        string Bonuses(Aion2EquippedItem? i) => string.Join(" ", i?.Arcana?.SkillBonuses.Select(k => $"{k.SkillId}+{k.Level}") ?? Array.Empty<string>());
        Aion2EquippedItem? compass = entities.LocalEquipment.FirstOrDefault(i => i.SlotIndex == 43);
        Aion2EquippedItem? mirror = entities.LocalEquipment.FirstOrDefault(i => i.SlotIndex == 45);
        bool compassOk = compass is { ItemId: 810330001, Enchant: 2, Arcana: { EnchantExp: 600, GodStatId: 8, GodValue: 22 } }
            && Bonuses(compass) == "11280000+1 11260000+2 11010000+1 11050000+2";
        bool mirrorOk = mirror is { ItemId: 810530001, Enchant: 2, Arcana: { EnchantExp: 3800, GodStatId: 9, GodValue: 22 } }
            && Bonuses(mirror) == "11800000+1 11780000+3 11760000+1 11740000+1";
        Console.WriteLine($"  -> Kompass +2: 600 experience, Vaizel 22, four skill bonuses: {compassOk}");
        Console.WriteLine($"  -> Spiegel +2: 3.800 experience, Kaisinel 22, four skill bonuses: {mirrorOk}");

        // the login of 2026-10-29 sent some entries with one more zero byte between the size field and the slot index: the compass again, shifted
        int sizeAt = body.AsSpan().IndexOf(new byte[] { 0x52, 0, 0, 0, 0x2b });
        byte[] shiftedBody = body[..(sizeAt + 4)].Concat(new byte[] { 0 }).Concat(body[(sizeAt + 4)..]).ToArray();
        var shiftedWire = new List<byte>();
        int shiftedLength = shiftedBody.Length + 4;
        while (shiftedLength >= 0x80)
        {
            shiftedWire.Add((byte)(shiftedLength & 0x7f | 0x80));
            shiftedLength >>= 7;
        }

        shiftedWire.Add((byte)shiftedLength);
        shiftedWire.AddRange(shiftedBody);
        using var shiftedSource = new Aion2PacketCombatSource(Aion2Protocol.Load());
        shiftedSource.Ingest(Segment(500, shiftedWire.ToArray()));
        Aion2EquippedItem? shiftedCompass = ((Aion2EntityDirectory)shiftedSource.Entities).LocalEquipment.FirstOrDefault(i => i.SlotIndex == 43);
        bool shiftedOk = shiftedCompass is { ItemId: 810330001, Enchant: 2, Arcana: { EnchantExp: 600, GodStatId: 8, GodValue: 22 } }
            && Bonuses(shiftedCompass) == "11280000+1 11260000+2 11010000+1 11050000+2";
        Console.WriteLine($"  -> Kompass with one extra zero byte behind the size field is read the same: {shiftedOk}");

        // the file on disk keeps them; an entry saved by an older meter has none
        var saved = JsonSerializer.Deserialize<Aion2SavedCharacter.SavedItem>(JsonSerializer.Serialize(new Aion2SavedCharacter.SavedItem(43, 810330001, 2, Arcana: compass?.Arcana)));
        var older = JsonSerializer.Deserialize<Aion2SavedCharacter.SavedItem>("""{"Slot":43,"ItemId":810330001,"Enchant":2}""");
        bool disk = saved?.Arcana is { EnchantExp: 600, GodValue: 22 } && saved.Arcana.SkillBonuses.Count == 4 && older is { Arcana: null };
        Console.WriteLine($"  -> saved with the character file and read back (an older entry without them still loads): {disk}");

        // the profile upload carries them (own character only, camelCase like every upload field); a piece without them sends none
        var uploadJson = new System.Text.Json.JsonSerializerOptions { PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase, DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };
        string sent = JsonSerializer.Serialize(AionDPS.Ui.UploadCoordinator.GearUpload(compass!), uploadJson);
        string plainSent = JsonSerializer.Serialize(AionDPS.Ui.UploadCoordinator.GearUpload(new Aion2EquippedItem(1, 110150026, 3)), uploadJson);
        bool upload = sent.Contains("\"arcana\":{\"exp\":600,\"god\":8,\"godValue\":22,\"skillBonuses\":[{\"skill\":11280000,\"level\":1},{\"skill\":11260000,\"level\":2},{\"skill\":11010000,\"level\":1},{\"skill\":11050000,\"level\":2}]}")
            && !plainSent.Contains("arcana");
        Console.WriteLine($"  -> the profile upload carries experience, god stat and skill bonuses of an arcana piece, and nothing for other pieces: {upload}");

        // the pieces of level 90 carry two god stats (cut out of the login of 2026-12-16): Waage der Unbeugsamkeit +5, Leben 15 and Zerstoerung 15, four skill bonuses
        byte[] libraBody = Convert.FromHexString("1156" + "773b513001000000000000000b2e00000000000000000000000005000000000000000000000000005f000000002e0000000000000000000003000000000000000000000000020a000f0000000d000f000000000004d0ffa70001b0e6b3000140d5b2000130aeb2000104d0ffa70002b0e6b3000140d5b2000030aeb200020000000032271400000d0000e2b5793131000000000000000e0000000000000000000000000000a53e0700002e0000f152fc1f0100000000000000124400000000000000000000000000");
        var libraWire = new List<byte>();
        int libraLength = libraBody.Length + 4;
        while (libraLength >= 0x80)
        {
            libraWire.Add((byte)(libraLength & 0x7f | 0x80));
            libraLength >>= 7;
        }

        libraWire.Add((byte)libraLength);
        libraWire.AddRange(libraBody);
        using var libraSource = new Aion2PacketCombatSource(Aion2Protocol.Load());
        libraSource.Ingest(Segment(500, libraWire.ToArray()));
        Aion2EquippedItem? libra = ((Aion2EntityDirectory)libraSource.Entities).LocalEquipment.FirstOrDefault(i => i.SlotIndex == 46);
        bool libraOk = libra is { ItemId: 810630007, Enchant: 5, Arcana: { GodStatId: 10, GodValue: 15, ExtraGods: { Count: 1 } } }
            && libra.Arcana.ExtraGods![0] is { Id: 13, Value: 15 } && Bonuses(libra) == "11010000+3 11790000+2 11720000+1 11710000+3";
        string libraSent = JsonSerializer.Serialize(AionDPS.Ui.UploadCoordinator.GearUpload(libra!), uploadJson);
        bool libraUp = libraSent.Contains("\"god\":10,\"godValue\":15") && libraSent.Contains("\"extraGods\":[{\"god\":13,\"value\":15}]");
        Console.WriteLine($"  -> Waage der Unbeugsamkeit (Stufe 90): two god stats Leben 15 and Zerstoerung 15, four skill bonuses: {libraOk}; the upload carries both: {libraUp}");
        return compassOk && mirrorOk && shiftedOk && disk && upload && libraOk && libraUp;
    }

    /// <summary>The Pantheon of the login, cut out of the real frames of 2026-10-27 (Nunzio, checked against the Pantheon window): preset 1 holds eight decorations
    /// (paintings Teinas Portraet 43, Handelsgilde 9, Essenzextraktionsmeister 61, the statues 1008 1021 1004 1023, the colossus 5015), eleven are registered; presets
    /// 2 and 3 are empty. 0x8ce2 ends with the active setup, 0xaf8a lists the registered ones, 0x96e2 is the setup of the tab the window shows.</summary>
    private static bool RunAion2PantheonScenario()
    {
        Console.WriteLine("[selftest] Aion 2 Pantheon (setups per preset, registered decorations):");
        const string setup = "0101112b0000000109000000023d00000003000000000400000000050000000006000000000700000000080000000009000000000a000000000b000000000cf00300000dfd0300000eec0300000fff03000010971300001100";
        string loginState = "8ce2" + new string('0', 80) + setup[..^2]; // the real block closes the frame; what comes before it is of no interest here
        string registered = "af8a0bf00300000d0900000002ee030000002b000000013d00000003ec0300000fe903000000ea03000000fd0300000eff030000109713000011";
        static byte[] Wire(params string[] frames)
        {
            var wire = new List<byte>();
            foreach (string hex in frames)
            {
                byte[] body = Convert.FromHexString(hex);
                int length = body.Length + 4;
                while (length >= 0x80)
                {
                    wire.Add((byte)(length & 0x7f | 0x80));
                    length >>= 7;
                }

                wire.Add((byte)length);
                wire.AddRange(body);
            }

            return wire.ToArray();
        }

        using var source = new Aion2PacketCombatSource(Aion2Protocol.Load());
        uint seq = 500;
        void Send(params string[] frames)
        {
            byte[] wire = Wire(frames);
            source.Ingest(Segment(seq, wire));
            seq += (uint)wire.Length;
        }

        Send(loginState, registered);
        var entities = (Aion2EntityDirectory)source.Entities;
        string Slots(int preset) => entities.LocalPantheon is { } p && p.Presets.TryGetValue(preset, out var list) ? string.Join(" ", list.Select(k => $"{k.Slot}:{k.Id}")) : "-";
        bool login = Slots(1) == "1:43 2:9 3:61 13:1008 14:1021 15:1004 16:1023 17:5015"
            && entities.LocalPantheon is { Owned.Count: 11 } own && own.Owned.Contains(1006) && own.Owned.Contains(1001) && own.Owned.Contains(1002);
        Console.WriteLine($"  -> the login gives preset 1 with eight decorations and eleven registered: {login}");

        // since December two bytes follow the block (the end of Aahz's real login of 2026-12-30)
        using var newer = new Aion2PacketCombatSource(Aion2Protocol.Load());
        newer.Ingest(Segment(500, Wire("8ce2" + new string('0', 80)
            + "0101113400000001760000000223000000037700000004780000000536000000066d0000000767000000087a00000009b10000000a350000000bbb0000000ce80300000d210400000eff0300000f1e04000010921300001100"[..^2] + "0100")));
        string now = ((Aion2EntityDirectory)newer.Entities).LocalPantheon is { } today && today.Presets.TryGetValue(1, out var set) ? string.Join(" ", set.Select(k => $"{k.Slot}:{k.Id}")) : "-";
        bool trailed = now == "1:52 2:118 3:35 4:119 5:120 6:54 7:109 8:103 9:122 10:177 11:53 12:187 13:1000 14:1057 15:1023 16:1054 17:5010";
        Console.WriteLine($"  -> the login of the December client, with two more bytes behind the setup: {trailed}");

        // Aahz registering painting 93 (2026-12-30 17:30:07): it joins the list at once, a second time changes nothing, without a list it is not taken for all of them
        using var fresh = new Aion2PacketCombatSource(Aion2Protocol.Load());
        fresh.Ingest(Segment(500, Wire("b08a5d000000")));
        Send("b08a5d000000", "b08a5d000000");
        bool joins = entities.LocalPantheon is { Owned.Count: 12 } grown && grown.Owned.Contains(93) && grown.Presets.ContainsKey(1)
            && ((Aion2EntityDirectory)fresh.Entities).LocalPantheon is null;
        Console.WriteLine($"  -> a decoration just registered joins the list without a new login: {joins}");

        // the window: the colossus taken out (slot 17 empty) replaces preset 1, an empty tab 2 is stored as empty
        string withoutColossus = setup.Replace("97130000", "00000000");
        Send("96e2" + withoutColossus, "96e2" + "01020000");
        bool changes = Slots(1) == "1:43 2:9 3:61 13:1008 14:1021 15:1004 16:1023" && Slots(2) == "" && Slots(3) == "-";
        Console.WriteLine($"  -> a change replaces its preset, an empty tab is stored empty, an unseen one stays unknown: {changes}");

        // bytes that are not a setup (slots out of order, a tab 4) change nothing
        string shuffled = setup.Replace("0109000000", "0209000000");
        Send("96e2" + shuffled, "96e2" + "01040000");
        bool foreign = Slots(1) == "1:43 2:9 3:61 13:1008 14:1021 15:1004 16:1023" && Slots(2) == "" && Slots(3) == "-" && Slots(4) == "-";
        Console.WriteLine($"  -> something that is not a setup is ignored: {foreign}");

        // the character file keeps it, an older file without it still loads; the upload carries it in camelCase, empty slots left out
        var saved = JsonSerializer.Deserialize<Aion2SavedCharacter>(JsonSerializer.Serialize(new Aion2SavedCharacter
        {
            Pantheon = new Aion2SavedCharacter.SavedPantheon(new() { new(1, new() { new(1, 43), new(17, 5015) }) }, new() { 43, 5015 }),
        }));
        var older = JsonSerializer.Deserialize<Aion2SavedCharacter>("""{"Name":"Aahz"}""");
        bool disk = saved?.Pantheon is { Owned.Count: 2 } sp && sp.Presets[0].Slots[1].Id == 5015 && older is { Pantheon: null };
        Console.WriteLine($"  -> saved with the character file and read back (an older file without it still loads): {disk}");
        var uploadJson = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };
        string sent = JsonSerializer.Serialize(new AionDPS.Upload.ProfilePantheonUpload(
            new[] { new AionDPS.Upload.ProfilePantheonPresetUpload(1, new[] { new AionDPS.Upload.ProfilePantheonSlotUpload(1, 43) }) }, new[] { 43, 9 }), uploadJson);
        bool upload = sent == "{\"presets\":[{\"preset\":1,\"slots\":[{\"slot\":1,\"id\":43}]}],\"owned\":[43,9]}";
        Console.WriteLine($"  -> the profile upload carries presets, slots and registered decorations: {upload}");
        return login && trailed && joins && changes && foreign && disk && upload;
    }

    /// <summary>The action bars of the login (0x8ce2), cut out of the real frames of 2026-11-01: Aahz (Gladiator) has three filled pages, Nunzio (Ranger) two and an unused third.
    /// Checked against the game's action bar window: slot 1 of Aahz page 2 is Furorausbruch with Abwaertsschlag and Zerreissender Schlag stepping in.</summary>
    private static bool RunAion2ActionBarScenario()
    {
        Console.WriteLine("[selftest] Aion 2 action bars (three pages, priorities):");
        const string aahz = "030100e026a80004e026a80000000000000000000000000003010130ccad000430ccad00605fa900d070aa00d0ffa700030102f0beaa0004f0beaa000057ad0000000000000000000301039045ac00049045ac000000000000000000000000000301047086a900047086a900000000000000000000000000020105040000000000000000000000000000000002010604000000000000000000000000000000000201070400000000000000000000000000000000030114109ca80004109ca80000000000000000000000000003011500e6aa000400e6aa00a06cac000000000000000000030116801eac0004801eac0000000000000000000000000003011740f3ad000440f3ad0050a9ab000000000000000000030200e026a80004e026a80000000000000000000000000003020130ccad000430ccad00d070aa00d0ffa70000000000030202f0beaa0004f0beaa000057ad0000000000000000000302039045ac00049045ac000000000000000000000000000302047086a900047086a90000000000000000000000000002020504000000000000000000000000000000000202060400000000000000000000000000000000030207605fa90004605fa900000000000000000000000000030214109ca80004109ca80000000000000000000000000003021500e6aa000400e6aa00a06cac000000000000000000030216801eac0004801eac0000000000000000000000000003021740f3ad000440f3ad0050a9ab000000000000000000030300e026a80004e026a800000000000000000000000000030301605fa90004605fa900d070aa00d0ffa70000000000030302f0beaa0004f0beaa000057ad0000000000000000000303039045ac00049045ac000000000000000000000000000303044011a900044011a900000000000000000000000000030305801eac0004801eac0000000000000000000000000002030604000000000000000000000000000000000203070400000000000000000000000000000000030314109ca80004109ca800000000000000000000000000030315a06cac0004a06cac0000e6aa00000000000000000003031620a5ad000420a5ad0000000000000000000000000003031740f3ad000440f3ad0050a9ab000000000000000000";
        const string nunzio = "030100a0edd50004a0edd500000000000000000000000000030101304dd70004304dd700509bd700e089d60000d8d60003010210ffd6000410ffd60000000000000000000000000003010390c6d5000490c6d500000000000000000000000000030104705ada0004705ada00e06bdb00e0fad800000000000201050400000000000000000000000000000000030106d062d60004d062d600a0cfda00000000000000000003010790a8da000490a8da00000000000000000000000000020114040000000000000000000000000000000002011504000000000000000000000000000000000301169037d800049037d800000000000000000000000000030117f0b0d60004f0b0d600000000000000000000000000030200a0edd50004a0edd500000000000000000000000000030201304dd70004304dd700d062d600a0cfda000000000003020210ffd6000410ffd60000000000000000000000000003020390c6d5000490c6d500000000000000000000000000030204705ada0004705ada00e06bdb00e0fad80000000000020205040000000000000000000000000000000003020690a8da000490a8da00000000000000000000000000030207509bd70004509bd700c01ddb0000d8d60000000000020214040000000000000000000000000000000002021504000000000000000000000000000000000302169037d800049037d800000000000000000000000000030217f0b0d60004f0b0d600000000000000000000000000020300040000000000000000000000000000000002030104000000000000000000000000000000000203020400000000000000000000000000000000020303040000000000000000000000000000000002030404000000000000000000000000000000000203050400000000000000000000000000000000020306040000000000000000000000000000000002030704000000000000000000000000000000000203140400000000000000000000000000000000020315040000000000000000000000000000000002031604000000000000000000000000000000000203170400000000000000000000000000000000";
        static byte[] Frame(string pages) => Convert.FromHexString("8ce2" + "010101140000000000000000" + pages + "0102030405060708");
        bool aahzRead = Aion2FrameDecoder.TryReadActionBars(Frame(aahz)[2..], out var a);
        string Slot(Dictionary<int, IReadOnlyList<Aion2ActionSlot>> pages, int page, int slot) =>
            pages[page].FirstOrDefault(k => k.Slot == slot) is { } k ? $"{k.SkillId}>{string.Join(",", k.Fallbacks)}" : "-";
        bool aahzOk = aahzRead && a.Count == 3 && a[1].Count == 9 && a[2].Count == 10 && a[3].Count == 10
            && Slot(a, 1, 1) == "11390000>11100000,11170000,11010000" && Slot(a, 2, 1) == "11390000>11170000,11010000" && Slot(a, 2, 7) == "11100000>" && Slot(a, 1, 7) == "-" && Slot(a, 3, 21) == "11300000>11200000";
        Console.WriteLine($"  -> three pages with nine, ten and ten filled slots, the priorities in order, an empty slot left out: {aahzOk}");
        bool nunzioRead = Aion2FrameDecoder.TryReadActionBars(Frame(nunzio)[2..], out var n);
        bool nunzioOk = nunzioRead && n[1].Count == 9 && n[2].Count == 9 && n[3].Count == 0;
        Console.WriteLine($"  -> an unused third page comes out empty: {nunzioOk}");
        byte[] broken = Frame(aahz);
        broken[2 + 12 + 24 * 5 + 7] = 9; // an empty slot with a stray byte in its zeros: not the block
        bool strict = !Aion2FrameDecoder.TryReadActionBars(broken[2..], out _) && !Aion2FrameDecoder.TryReadActionBars(new byte[2000], out _);
        Console.WriteLine($"  -> bytes that are not exactly that block are ignored: {strict}");
        using var source = new Aion2PacketCombatSource(Aion2Protocol.Load());
        source.Ingest(Segment(900, Wire(Frame(aahz))));
        static byte[] Wire(byte[] body)
        {
            var wire = new List<byte>();
            int length = body.Length + 4;
            while (length >= 0x80)
            {
                wire.Add((byte)(length & 0x7f | 0x80));
                length >>= 7;
            }

            wire.Add((byte)length);
            wire.AddRange(body);
            return wire.ToArray();
        }

        var entities = (Aion2EntityDirectory)source.Entities;
        bool live = entities.LocalActionBars is { } bars && bars.Pages.Count == 3 && bars.Pages[2].Count == 10;
        Console.WriteLine($"  -> the login frame reaches the character's data: {live}");
        // The login state says which preset is active (in 40 of 40 logins its number was the page the bar on the screen showed); that page is the bar. A switch in the game brings the next page.
        byte[] third = Frame(aahz);
        third[3] = 3;
        using var onThird = new Aion2PacketCombatSource(Aion2Protocol.Load());
        onThird.Ingest(Segment(900, Wire(third)));
        var wearer = (Aion2EntityDirectory)onThird.Entities;
        var known = new[] { new Aion2SkillEntry(11380000, 10, 10), new Aion2SkillEntry(11110000, 10, 10) };
        wearer.SetLocalSkills(known);
        string OnBar() => string.Join(",", wearer.LocalSkills.Where(k => k.Equipped).Select(k => k.SkillId));
        bool page = wearer.ActivePreset == 3 && OnBar() == "11380000";
        wearer.SwitchPreset(1);
        wearer.SetLocalSkills(known);
        bool pages = page && OnBar() == "11110000" && wearer.LocalPresets.First(p => p.Index == 3).Skills.First(k => k.SkillId == 11380000).Equipped;
        Console.WriteLine($"  -> the login state names the active preset, the bar is the page of the preset: {pages}");
        var saved = JsonSerializer.Deserialize<Aion2SavedCharacter>(JsonSerializer.Serialize(new Aion2SavedCharacter
        {
            ActionBars = new() { new(1, new() { new(0, 11020000, new()), new(1, 11390000, new() { 11170000, 11010000 }) }) },
        }));
        var older = JsonSerializer.Deserialize<Aion2SavedCharacter>("""{"Name":"Aahz"}""");
        bool disk = saved?.ActionBars is { Count: 1 } sb && sb[0].Slots[1].Fallbacks.Count == 2 && older is { ActionBars: null };
        Console.WriteLine($"  -> saved with the character file and read back (an older file without it still loads): {disk}");
        var uploadJson = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };
        string sent = JsonSerializer.Serialize(new AionDPS.Upload.ProfileActionBarsUpload(new[] { new AionDPS.Upload.ProfileActionPageUpload(1, new[] { new AionDPS.Upload.ProfileActionSlotUpload(1, 11390000, new[] { 11170000 }) }) }), uploadJson);
        bool upload = sent == "{\"pages\":[{\"page\":1,\"slots\":[{\"slot\":1,\"skill\":11390000,\"fallbacks\":[11170000]}]}]}";
        Console.WriteLine($"  -> the profile upload carries pages, slots and priorities: {upload}");
        // The ability macros: the settings frame 0x2036 packs the character's settings JSON (the QuickSlotMacroPreset of Aahz, read from his login of 2026-11-02).
        const string settings = "{\"KeySetting\":{},\"QuickSlotMacroPreset\":{\"1\":{\"MacroList\":[{\"QuickSlotId\":1,\"MacroDelayMS\":10},{\"QuickSlotId\":2,\"MacroDelayMS\":10}]},"
            + "\"2\":{\"MacroList\":[{\"QuickSlotId\":1,\"MacroDelayMS\":10},{\"QuickSlotId\":7,\"MacroDelayMS\":25}]},\"3\":{\"MacroList\":[{\"QuickSlotId\":1,\"MacroDelayMS\":10},{\"QuickSlotId\":21,\"MacroDelayMS\":10}]}}}";
        static byte[] SettingsFrame(string json)
        {
            using var packed = new MemoryStream();
            using (var z = new System.IO.Compression.ZLibStream(packed, System.IO.Compression.CompressionLevel.Optimal, true))
            {
                z.Write(Encoding.Unicode.GetBytes(json + "\0"));
            }

            var frame = new List<byte>(Convert.FromHexString("2036" + "0000" + "f81a" + "00000000" + "353b030000001805" + "a46ebc111e360000"));
            frame.AddRange(packed.ToArray());
            frame.AddRange(new byte[361]);
            return frame.ToArray();
        }

        bool macroRead = Aion2FrameDecoder.TryReadMacros(SettingsFrame(settings), out var m);
        bool macroOk = macroRead && m.Count == 3 && m[1].Select(x => x.Slot).SequenceEqual(new[] { 1, 2 }) && m[2][1] is { Slot: 7, DelayMs: 25 } && m[3][1].Slot == 21;
        Console.WriteLine($"  -> the ability macros of the three presets come out of the packed settings (slot and delay per step): {macroOk}");
        bool macroNone = Aion2FrameDecoder.TryReadMacros(SettingsFrame("{\"KeySetting\":{}}"), out var none) && none.Count == 0 && !Aion2FrameDecoder.TryReadMacros(new byte[400], out _);
        Console.WriteLine($"  -> settings without a macro give none, bytes that are no settings are ignored: {macroNone}");
        byte[] settingsBody = SettingsFrame(settings);
        var settingsWire = new List<byte>();
        int settingsLength = settingsBody.Length + 4;
        while (settingsLength >= 0x80)
        {
            settingsWire.Add((byte)(settingsLength & 0x7f | 0x80));
            settingsLength >>= 7;
        }

        settingsWire.Add((byte)settingsLength);
        settingsWire.AddRange(settingsBody);
        using var macroSource = new Aion2PacketCombatSource(Aion2Protocol.Load());
        macroSource.Ingest(Segment(900, settingsWire.ToArray()));
        bool macroLive = ((Aion2EntityDirectory)macroSource.Entities).LocalMacros is { } macros && macros.Count == 3 && macros[2][1].DelayMs == 25;
        Console.WriteLine($"  -> the settings frame reaches the character's data: {macroLive}");
        // the game changed this frame's opcode (0xf9a8 on 2026-11-21; here another one the stream framing accepts): it is found by what it carries
        byte[] movedBody = SettingsFrame(settings);
        movedBody[0] = 0x45;
        movedBody[1] = 0x36;
        movedBody = movedBody.Concat(new byte[1000]).ToArray(); // the real frame is 1.2-2.7 KB
        var movedWire = new List<byte>();
        int movedLength = movedBody.Length + 4;
        while (movedLength >= 0x80)
        {
            movedWire.Add((byte)(movedLength & 0x7f | 0x80));
            movedLength >>= 7;
        }

        movedWire.Add((byte)movedLength);
        movedWire.AddRange(movedBody);
        using var movedSource = new Aion2PacketCombatSource(Aion2Protocol.Load());
        movedSource.Ingest(Segment(900, movedWire.ToArray()));
        bool macroMoved = ((Aion2EntityDirectory)movedSource.Entities).LocalMacros is { } movedMacros && movedMacros.Count == 3 && movedMacros[2][1].DelayMs == 25;
        // seen on 2026-12-24: opcode be8a and only six bytes in front of the packed settings
        macroMoved &= Aion2FrameDecoder.TryReadMacros(Convert.FromHexString("be8aed129c3a0000").Concat(SettingsFrame(settings)[26..]).ToArray(), out var shorter) && shorter.Count == 3;
        Console.WriteLine($"  -> the settings frame is found under another opcode and with a shorter head too: {macroMoved}");
        var savedMacro = JsonSerializer.Deserialize<Aion2SavedCharacter>(JsonSerializer.Serialize(new Aion2SavedCharacter { Macros = new() { new(2, new() { new(1, 10), new(7, 25) }) } }));
        bool macroDisk = savedMacro?.Macros is { Count: 1 } sm && sm[0].Steps[1].DelayMs == 25 && older is { Macros: null };
        string macroSent = JsonSerializer.Serialize(new AionDPS.Upload.ProfileActionPageUpload(2, Array.Empty<AionDPS.Upload.ProfileActionSlotUpload>(), new[] { new AionDPS.Upload.ProfileMacroStepUpload(7, 25) }), uploadJson);
        bool macroUpload = macroSent == "{\"page\":2,\"slots\":[],\"macro\":[{\"slot\":7,\"delayMs\":25}]}";
        Console.WriteLine($"  -> saved with the character file, sent with the page of its preset: {macroDisk && macroUpload}");
        return aahzOk && nunzioOk && strict && live && pages && disk && upload && macroOk && macroNone && macroLive && macroMoved && macroDisk && macroUpload;
    }

    /// <summary>The species knowledge of the pet window, cut out of the real login frame 0x0090 of 2026-10-05
    /// (five blocks, the stray bytes aa/fb/bb/ab/2a between slots included) and checked against what the
    /// window showed: Fera level 7 with 31800 progress and LP 43, Angriffskraft (Fera) 5 ...; Cognia maxed.</summary>
    private static bool RunAion2SpeciesScenario()
    {
        Console.WriteLine("[selftest] Aion 2 species knowledge (pet window):");
        byte[] body = Convert.FromHexString("00905a5a5a5a5a5a5a5a5a5a5a5a5a5a5a5a5a5a5a5a"
            + "02020a0000000000000000000000030109000532000e00000000000000fb01028d01090000000000000002046e001e00000000000000030413000c00000000000000040413000600000000000000bb05018e0106000000000000000604bd019100000000000000070450021d00000000000000080468001900000000000000ab0209000000000000000000000000010000000000000000000000020000000000000000000000030000000000000000000000aa040000000000000000000000050000000000000000000000060000000000000000000000070000000000000000000000aa0800000000000000000000000309000000000000000000000000010000000000000000000000020000000000000000000000aa030000000000000000000000040000000000000000000000050000000000000000000000060000000000000000000000aa070000000000000000000000080000000000000000000000030307000000387c0000000000000301070003c1002b00000000000000010291010500000000000000aa02036e001b000000000000000303c1003c00000000000000040291010900000000000000050194010900000000000000aa0601c70006000000000000000207000000000000000000000000010000000000000000000000020000000000000000000000aa030000000000000000000000040000000000000000000000050000000000000000000000060000000000000000000000aa0307000000000000000000000000010000000000000000000000020000000000000000000000030000000000000000000000aa040000000000000000000000050000000000000000000000060000000000000000000000040407000000e2040000000000000301070002c7001400000000000000aa0102a001110000000000000002019e0107000000000000000301c1000f0000000000000004029c010800000000000000aa05019c01050000000000000006019a013a000000000000000207000000000000000000000000010000000000000000000000aa020000000000000000000000030000000000000000000000040000000000000000000000050000000000000000000000aa0600000000000000000000000307000000000000000000000000010000000000000000000000020000000000000000000000aa030000000000000000000000040000000000000000000000050000000000000000000000060000000000000000000000aa050507000000b0040000000000000301070001a4010a000000000000000101a8010e000000000000000202a8010d00000000000000030339006100000000000000aa0402a20149000000000000000502a3010e000000000000000601a8010d000000000000000207000000000000000000000000aa010000000000000000000000020000000000000000000000030000000000000000000000040000000000000000000000aa0500000000000000000000000600000000000000000000000307000000000000000000000000010000000000000000000000aa020000000000000000000000030000000000000000000000040000000000000000000000050000000000000000000000aa0600000000000000000000000606070000000019000000000000030107000262000600000000000000010334004f0000000000000002034f021200000000000000aa03012c001c0000000000000004034b020b000000000000000503ff001700000000000000060180000600000000000000aa0207000000000000000000000000010000000000000000000000020000000000000000000000030000000000000000000000aa0400000000000000000000000500000000000000000000000600000000000000000000000307000000000000000000000000aa0100000000000000000000000200000000000000000000000300000000000000000000000400000000000000000000002a05000000000000000000000006000000000000000000000001");
        var wire = new List<byte>();
        int length = body.Length + 4;
        while (length >= 0x80)
        {
            wire.Add((byte)(length & 0x7f | 0x80));
            length >>= 7;
        }

        wire.Add((byte)length);
        wire.AddRange(body);
        Aion2Protocol protocol = Aion2Protocol.Load();
        using var source = new Aion2PacketCombatSource(protocol);
        source.Ingest(Segment(400, wire.ToArray()));
        var species = ((Aion2EntityDirectory)source.Entities).LocalSpecies.ToDictionary(k => k.SpeciesId);

        bool levels = species.Count == 5
            && species[2] is { Level: 10, Progress: 0 } && species[3] is { Level: 7, Progress: 31800 }
            && species[4] is { Level: 7, Progress: 1250 } && species[5] is { Level: 7, Progress: 1200 } && species[6] is { Level: 7, Progress: 6400 };
        string Effects(int id) => string.Join(" ", species[id].Effects.Select(e => $"{e.Page}.{e.Slot}:{e.StatId}={e.Value}"));
        bool fera = species.Count == 5 && Effects(3) == "1.0:193=43 1.1:401=5 1.2:110=27 1.3:193=60 1.4:401=9 1.5:404=9 1.6:199=6";
        bool cognia = species.Count == 5 && species[2].Effects.Count == 9 && species[2].Effects[0].StatId == 50 && species[2].Effects[0].Value == 14
            && species[2].Effects[6].StatId == 445 && species[2].Effects[6].Value == 145 && species[2].Effects[8].StatId == 104 && species[2].Effects[8].Value == 25;
        bool others = species.Count == 5
            && Effects(4) == "1.0:199=20 1.1:416=17 1.2:414=7 1.3:193=15 1.4:412=8 1.5:412=5 1.6:410=58"
            && Effects(5) == "1.0:420=10 1.1:424=14 1.2:424=13 1.3:57=97 1.4:418=73 1.5:419=14 1.6:424=13"
            && Effects(6) == "1.0:98=6 1.1:52=79 1.2:591=18 1.3:44=28 1.4:587=11 1.5:255=23 1.6:128=6";
        Console.WriteLine($"  -> five species with level and progress (Fera 7 / 31800, Natura 7 / 1250, Varia 7 / 1200, Specia 7 / 6400, Cognia 10): {levels}");
        Console.WriteLine($"  -> Fera effects as the window showed them (LP 43, Angriffskraft 5, Präzision 27, LP 60 ...): {fera}");
        Console.WriteLine($"  -> Cognia: nine effects, Angriffskraft (Boss) 14 first, Eisenwall 1,45 %, Zusatzpräzision 25: {cognia}");
        Console.WriteLine($"  -> Natura, Varia and Specia effects as shown: {others}");
        return levels && fera && cognia && others;
    }

    /// <summary>Skill presets: the server sends only the active one. A switch parks the old preset's skills, stigmas and stone choices, the
    /// burst after it fills the new one (a stigma it does not list is dropped, the stones it does not resend stay), a switch back brings the
    /// parked one back, and all of it survives a restart.</summary>
    private static bool RunAion2PresetScenario()
    {
        Console.WriteLine("[selftest] Aion 2 skill presets:");
        const int keen = 11020000, rage = 11390000, tenacious = 11380000, lunge = 11400000;
        var directory = new Aion2EntityDirectory();
        directory.SetLocalCharacter(new Aion2CharacterInfo(331, "Aahz", 6, 45, new[] { new Aion2EquippedItem(1, 110150026) }, DateTime.Now));
        directory.SwitchPreset(1);
        directory.SetLocalSkills(new[] { new Aion2SkillEntry(keen, 17, 10), new Aion2SkillEntry(rage, 5, 5), new Aion2SkillEntry(lunge, 20, 20) });
        directory.SetLocalStigmas(new HashSet<int> { rage, lunge }, new HashSet<int> { rage, lunge });
        directory.SetLocalSpecSlots(new Dictionary<int, int[]> { [keen] = new[] { 1, 4, 0 } }, new HashSet<int>());
        bool first = directory.ActivePreset == 1 && directory.LocalSkills.First(k => k.SkillId == keen).Stones!.SequenceEqual(new[] { 1, 4, 0 })
            && directory.LocalSkills.Count(k => k.Stigma) == 2;

        // Switch to preset 2: its list has Tenaciousness instead of Rage Burst, a lower Crushing level and other stones for Keen Strike.
        directory.SwitchPreset(2);
        bool emptyAtSwitch = directory.LocalSkills.Count == 0;
        directory.SetLocalSpecSlots(new Dictionary<int, int[]> { [keen] = new[] { 3, 2, 0 }, [tenacious] = new[] { 1, 2, 3, 4, 0 } }, new HashSet<int> { tenacious });
        directory.SetLocalSkills(new[] { new Aion2SkillEntry(keen, 17, 10), new Aion2SkillEntry(tenacious, 5, 5), new Aion2SkillEntry(lunge, 20, 20) });
        var second = directory.LocalSkills;
        bool second2 = second.First(k => k.SkillId == keen).Stones!.SequenceEqual(new[] { 3, 2, 0 })
            && second.Where(k => k.Stigma).Select(k => k.SkillId).OrderBy(k => k).SequenceEqual(new[] { tenacious, lunge })
            && second.All(k => k.SkillId != rage);

        var presets = directory.LocalPresets;
        bool both = presets.Count == 2 && presets[0].Index == 1 && !presets[0].Active && presets[1].Index == 2 && presets[1].Active
            && presets[0].Skills.First(k => k.SkillId == keen).Stones!.SequenceEqual(new[] { 1, 4, 0 })
            && presets[0].Skills.Any(k => k.SkillId == rage && k.Stigma) && presets[0].Skills.All(k => k.SkillId != tenacious);

        // A restart keeps both, with the active one marked.
        var next = new Aion2EntityDirectory();
        next.RestoreFrom(directory.ToSaved()!);
        var back = next.LocalPresets;
        bool restored = next.ActivePreset == 2 && back.Count == 2 && back[0].Skills.Any(k => k.SkillId == rage && k.Stigma)
            && back[1].Skills.First(k => k.SkillId == keen).Stones!.SequenceEqual(new[] { 3, 2, 0 });

        // Back to preset 1: its own skills return at once.
        directory.SwitchPreset(1);
        bool returned = directory.LocalSkills.First(k => k.SkillId == keen).Stones!.SequenceEqual(new[] { 1, 4, 0 }) && directory.LocalSkills.Any(k => k.SkillId == rage && k.Stigma);

        // A file from before the presets: both stigmas of two presets flagged, no preset known. The login list names the four of the active
        // one and replaces the flags; the first word on the preset is adopted, not parked as preset 1.
        var legacy = new Aion2EntityDirectory();
        legacy.RestoreFrom(new Aion2SavedCharacter
        {
            Name = "Aahz", ClassCode = 6, Level = 45, SavedAt = DateTime.Now,
            Skills = { new Aion2SavedCharacter.SavedSkill(rage, 5, 5, true), new Aion2SavedCharacter.SavedSkill(tenacious, 5, 5, true), new Aion2SavedCharacter.SavedSkill(lunge, 20, 20, true) },
        });
        legacy.SwitchPreset(2);
        legacy.SetLocalStigmas(new HashSet<int> { rage, lunge }, new HashSet<int> { rage, lunge });
        bool oldFile = legacy.ActivePreset == 2 && legacy.LocalPresets.Count == 1 && legacy.LocalPresets[0].Index == 2
            && legacy.LocalSkills.Where(k => k.Stigma).Select(k => k.SkillId).OrderBy(k => k).SequenceEqual(new[] { rage, lunge }.OrderBy(k => k));

        Console.WriteLine($"  -> a file from before the presets: its first preset word is adopted and the login stigmas replace its flags: {oldFile}");
        Console.WriteLine($"  -> preset 1 keeps its stones and two stigmas: {first}");
        Console.WriteLine($"  -> the burst after a switch fills preset 2 (own stones, Tenaciousness not Rage Burst): {emptyAtSwitch && second2}");
        Console.WriteLine($"  -> both presets are known, the active one marked: {both}");
        Console.WriteLine($"  -> a restart restores both: {restored}");
        Console.WriteLine($"  -> switching back brings preset 1 back: {returned}");
        return first && oldFile && emptyAtSwitch && second2 && both && restored && returned;
    }

    /// <summary>A switch to another character: its lists (boards, macros) arrive some seconds before the record that names it. Nothing may be saved or uploaded in that gap
    /// (the file of the previous character got the new character's boards), and once the record is there everything belongs to the new one.</summary>
    internal static bool RunAion2CharacterSwitchScenario()
    {
        Console.WriteLine("[selftest] Aion 2 character switch (lists before the record):");
        TimeSpan settled = Aion2EntityDirectory.RecordSettled;
        try
        {
            var directory = new Aion2EntityDirectory();
            directory.SetLocalCharacter(new Aion2CharacterInfo(331, "Aahz", 6, 45, Array.Empty<Aion2EquippedItem>(), DateTime.Now));
            directory.SetLocalDaevanion(new[] { new Aion2DaevanionBoard(11, new[] { 110113, 110033 }) });
            bool sameBefore = directory.ToSaved() is { } own && own.Name == "Aahz" && own.Daevanion.Count == 1;

            // Chumley logs in: his boards come first, his record later (the record of Aahz counts as old by now).
            Aion2EntityDirectory.RecordSettled = TimeSpan.Zero;
            Thread.Sleep(5);
            directory.SetLocalDaevanion(new[] { new Aion2DaevanionBoard(81, new[] { 810113, 810033, 810034 }) });
            bool gap = directory.LoginPending && directory.ToSaved() is null;
            directory.SetLocalCharacter(new Aion2CharacterInfo(900, "Chumley", 34, 45, Array.Empty<Aion2EquippedItem>(), DateTime.Now));
            bool after = !directory.LoginPending && directory.ToSaved() is { Name: "Chumley" } c && c.Daevanion.Count == 1 && c.Daevanion[0].Board == 81 && c.Daevanion[0].Nodes.Count == 3;

            // A fresh record (same login): boards right after it are saved at once.
            Aion2EntityDirectory.RecordSettled = TimeSpan.FromSeconds(20);
            var fresh = new Aion2EntityDirectory();
            fresh.SetLocalCharacter(new Aion2CharacterInfo(331, "Aahz", 6, 45, Array.Empty<Aion2EquippedItem>(), DateTime.Now));
            fresh.SetLocalDaevanion(new[] { new Aion2DaevanionBoard(11, new[] { 110113 }) });
            bool freshOk = !fresh.LoginPending && fresh.ToSaved() is { } f && f.Daevanion.Count == 1;

            // In 442 logins the lists came 7.9 s after the previous record at the earliest (a switch back after a few seconds): the guard must be open by then.
            bool early = settled < TimeSpan.FromSeconds(7.8);
            Console.WriteLine($"  -> the guard opens before the lists of the quickest switch can come: {early} ({settled.TotalSeconds:0} s after a record)");
            Console.WriteLine($"  -> the first character is saved as he is: {sameBefore}");
            Console.WriteLine($"  -> the boards of the next character, before his record, are not saved nor uploaded: {gap}");
            Console.WriteLine($"  -> with his record the boards are saved under his own name: {after}");
            Console.WriteLine($"  -> boards right after a fresh record are saved at once: {freshOk}");
            return sameBefore && gap && after && freshOk && early;
        }
        finally
        {
            Aion2EntityDirectory.RecordSettled = settled;
        }
    }

    /// <summary>The local player's data survives a meter restart: it is written when the game sends it
    /// and read back by the next session, which shows it (marked restored) without making the stale
    /// combat id the local player.</summary>
    internal static bool RunAion2CharacterStoreScenario()
    {
        Console.WriteLine("[selftest] Aion 2 character data kept across restarts:");
        string path = Path.Combine(Path.GetTempPath(), "aiondps-char-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var directory = new Aion2EntityDirectory();
            // Mirror what the source does: save on every fresh change.
            directory.CharacterChanged += _ =>
            {
                if (directory.ToSaved() is { } snapshot)
                {
                    Aion2CharacterStore.Save(path, snapshot);
                }
            };
            directory.SetLocalCharacter(new Aion2CharacterInfo(331, "Aahz", 6, 33, new[] { new Aion2EquippedItem(1, 110150026) }, DateTime.Now));
            directory.SetLocalEquipment(new[] { new Aion2EquippedItem(1, 110150026), new Aion2EquippedItem(17, 215250001, 4) });
            directory.SetLocalSkills(new[] { new Aion2SkillEntry(11010000, 12, 10) });
            directory.SetLocalDaevanion(new[] { new Aion2DaevanionBoard(11, new[] { 110113, 110033 }) });
            bool written = File.Exists(path);

            // A "new session": nothing yet, then the saved record is restored.
            var next = new Aion2EntityDirectory();
            if (Aion2CharacterStore.Load(path) is { } saved)
            {
                next.RestoreFrom(saved);
            }

            Aion2CharacterInfo? restored = next.LocalCharacter;
            bool header = restored is { Name: "Aahz", Level: 33, ClassCode: 6, Restored: true };
            bool lists = next.LocalEquipment.Any(i => i.ItemId == 215250001 && i.Enchant == 4)
                && next.LocalSkills.Any(s => s.SkillId == 11010000 && s.Level == 12 && s.BaseLevel == 10)
                && next.LocalDaevanion.Count == 1 && next.LocalDaevanion[0].NodeIds.Count == 2;
            bool notLocal = next.LocalPlayerId == -1; // the saved combat id belongs to a past session

            // Fresh data replaces the restored record.
            next.SetLocalCharacter(new Aion2CharacterInfo(2037, "Aahz", 6, 34, Array.Empty<Aion2EquippedItem>(), DateTime.Now));
            bool replaced = next.LocalCharacter is { Level: 34, Restored: false } && next.LocalPlayerId == 2037;
            bool className = Aion2SkillNames.ClassFromCode(6) == "Gladiator" && Aion2SkillNames.ClassFromCode(34) == "Chanter" && Aion2SkillNames.ClassFromCode(18) == "Assassin" && Aion2SkillNames.ClassFromCode(7) == "Gladiator" && Aion2SkillNames.ClassFromCode(3) is null;

            Console.WriteLine($"  -> the data is written to disk when the game sends it: {written}");
            Console.WriteLine($"  -> a new session restores name, level, gear with enchant, skills and boards: {header && lists}");
            Console.WriteLine($"  -> the restored record does not claim the old combat id as the local player: {notLocal}");
            Console.WriteLine($"  -> fresh data from the game replaces it: {replaced}");
            Console.WriteLine($"  -> class from the record's class code (Gladiator 6, Assassin 18, Chanter 34): {className}");
            return written && header && lists && notLocal && replaced && className;
        }
        finally
        {
            try
            {
                File.Delete(path);
            }
            catch (IOException)
            {
            }
        }
    }

    /// <summary>What the "player appeared" frame says about another player - class and faction from
    /// the class code, and the visible equipment: a real frame's head and item block (the long
    /// middle cut out), from the 2026-10-01 relog capture.</summary>
    private static bool RunAion2BossSpawnScenario()
    {
        Console.WriteLine("[selftest] Aion 2 boss recognition (monster-appears frames from a recorded Krao Cave run):");
        // Entity 30410 announced with NPC id 2300104 (Enhanced Harcon), entity 24155 with 2300171 (Ultimate Berk).
        string[] frames =
        {
            "4136caed010c2200c81823000002291745c609d96e4600000fc300a00c4300640180dddb0180dddb01640000006400000000000000000000000000000000000000504600005046000001000000000000000000000000000000000000000602110181969800ffffffffffffffff8075d52abb030000caed010114291745c609d96e4600000fc3110284969800ffffffffffffffff8075d52abb030000caed0101291745c609d96e4600000fc301002d0000000301b0040000b004000006b6e88b00",
            "4136dbbc010c22000b19230000026df41ac6973a684300002cc500983243007f0180859f0380859f03640000006400000000000000000000000000000000000000409c0000409c000001000000000000000000000000000000000000000603110181969800ffffffffffffffff8075d52abb030000dbbc0101086df41ac6973a684300002cc5110284969800ffffffffffffffff8075d52abb030000dbbc01016df41ac6973a684300002cc511045dae1201ffffffffffffffff8075d52abb030000dbbc01016df41ac6973a684300002cc501002d0000000301f0000000f0000000a5b5688a00",
        };
        Aion2Protocol protocol = Aion2Protocol.Load();
        using var source = new Aion2PacketCombatSource(protocol);
        uint seq = 900;
        foreach (string hex in frames)
        {
            byte[] body = Convert.FromHexString(hex);
            var wire = new List<byte>();
            int length = body.Length + 4;
            while (length >= 0x80)
            {
                wire.Add((byte)(length & 0x7f | 0x80));
                length >>= 7;
            }

            wire.Add((byte)length);
            wire.AddRange(body);
            source.Ingest(Segment(seq, wire.ToArray()));
            seq += (uint)wire.Count;
        }

        var entities = (Aion2EntityDirectory)source.Entities;
        bool harcon = entities.BossNpcIdOf(30410) == 2300104 && entities.NameFor(30410) == "Enhanced Harcon";
        bool berk = entities.BossNpcIdOf(24155) == 2300171 && entities.NameFor(24155) == "Ultimate Berk";
        bool mobIgnored = entities.BossNpcIdOf(12345) is null;
        Console.WriteLine($"  -> entity 30410 is Enhanced Harcon (NPC 2300104): {harcon}");
        Console.WriteLine($"  -> entity 24155 is Ultimate Berk (NPC 2300171): {berk}");
        Console.WriteLine($"  -> an unknown entity is no boss: {mobIgnored}");
        return harcon && berk && mobIgnored;
    }

    private static bool RunAion2SpawnHitPointsScenario()
    {
        Console.WriteLine("[selftest] Aion 2 spawn frame carries the boss's maximum hit points (frames cut from recordings):");
        // Raur (NPC 2300206) as entity 17998, Kromede's Desire (NPC 2300371) as entity 41941, the first spawn of the boss scenario (Enhanced Harcon, entity 30410).
        (int Entity, string Hex, long Max)[] frames =
        {
            (17998, "4136ce8c010c22002e1923000002679a0346bc70834500c0614400d83d43008701a0cdbe02a0cdbe02640000006400000000000000000000000000000000000000504600005046000001000000000000000000000000000000000000000602110181969800ffffffffffffffff8075d52abb030000ce8c010114679a0346bc70834500c06144110284969800ffffffffffffffff8075d52abb030000ce8c0101679a0346bc70834500c061440100360000000301b0040000b0040000f26d149f00", 5_220_000),
            (41941, "4136d5c7020c2200d3192300000242f15ac6790c814600c0524500a0664300a40180a5b20780a5b207640000006400000000000000000000000000000000000000409c0000409c000001000000000000000000000000000000000000000603110181969800ffffffffffffffff8075d52abb030000d5c702012842f15ac6790c814600c05245110284969800ffffffffffffffff8075d52abb030000d5c7020142f15ac6790c814600c05245110391cf1201ffffffffffffffff8075d52abb030000d5c7020142f15ac6790c814600c0524501003f0000000301b0040000b0040000f801000600", 15_504_000),
        };
        using var source = new Aion2PacketCombatSource(Aion2Protocol.Load());
        uint seq = 5000;
        foreach (var (_, hex, _) in frames)
        {
            byte[] body = Convert.FromHexString(hex);
            var wire = new List<byte>();
            int length = body.Length + 4;
            while (length >= 0x80)
            {
                wire.Add((byte)(length & 0x7f | 0x80));
                length >>= 7;
            }

            wire.Add((byte)length);
            wire.AddRange(body);
            source.Ingest(Segment(seq, wire.ToArray()));
            seq += (uint)wire.Count;
        }

        var entities = (Aion2EntityDirectory)source.Entities;
        bool ok = true;
        foreach (var (entity, _, max) in frames)
        {
            long? read = entities.HitPoints.SpawnMaxOf(entity);
            Console.WriteLine($"  -> entity {entity}: spawn max {read} (expected {max}), current {entities.HitPoints.SpawnCurrentOf(entity)}");
            ok &= read == max && entities.HitPoints.SpawnCurrentOf(entity) == max;
        }

        bool unknown = entities.HitPoints.SpawnMaxOf(999) is null && entities.HitPoints.HighestSeen(17998) is null;
        Console.WriteLine($"  -> no spawn seen -> null, and the spawn left the reading history alone: {unknown}");
        return ok && unknown;
    }

    private static bool RunAion2BossRealMaxScenario()
    {
        Console.WriteLine("[selftest] Aion 2 boss real maximum (spawn value, table value, group size, growth):");
        bool ok = true;
        void Check(string what, long actual, long expected)
        {
            Console.WriteLine($"  -> {what}: {actual:N0} (expected {expected:N0})");
            ok &= actual == expected;
        }

        // Full-HP spawn on an ordinary boss; the first reading is full.
        Check("spawn 5,220,000, seen at full", Aion2BossHp.Compute(5_220_000, 0, false, 1, 5_220_000, 5_220_000), 5_220_000);
        // Late joiner: first reading at 40 %, the spawn frame was missed, the table knows the maximum.
        Check("late joiner, table 5,220,000, first reading 40 %", Aion2BossHp.Compute(null, 5_220_000, false, 1, 2_088_000, 2_088_000), 5_220_000);
        // Spawn frame seen, table silent.
        Check("spawn 8,208,000, table empty, first reading 40 %", Aion2BossHp.Compute(8_208_000, 0, false, 1, 3_283_200, 3_283_200), 8_208_000);
        // Party-scaled Harcon: one player 61,500.
        Check("party-scaled 61,500, group of 5", Aion2BossHp.Compute(61_500, 61_500, true, 5, 307_500, 307_500), 307_500);
        Check("party-scaled 61,500, group of 3, readings show 3x", Aion2BossHp.Compute(61_500, 61_500, true, 3, 184_500, 184_500), 184_500);
        Check("party-scaled 61,500, group of 3, first reading 40 %", Aion2BossHp.Compute(61_500, 61_500, true, 3, 73_800, 73_800), 184_500);
        Check("party-scaled, group size unknown (1), readings already show 2x", Aion2BossHp.Compute(null, 61_500, true, 1, 123_000, 123_000), 123_000);
        Check("party-scaled, spawn already the group value (5 x 61,500), group of 5", Aion2BossHp.Compute(307_500, 61_500, true, 5, 306_000, 306_000), 307_500);
        Check("party-scaled, group of 6 clamps to 5", Aion2BossHp.Compute(61_500, 61_500, true, 6, 61_500, 61_500), 307_500);
        // No spawn, no table: the old rule.
        Check("no spawn, no table", Aion2BossHp.Compute(null, 0, false, 1, 1_000_000, 1_200_000), 1_200_000);
        // Talisra-like growth: the buff raised the hit points above the spawn value.
        Check("growth above the spawn value", Aion2BossHp.Compute(10_000_000, 10_000_000, false, 1, 10_400_000, 10_400_000), 10_400_000);
        return ok;
    }

    private static Aion2SeenProfile? SeenFromFrame(string bodyHex)
    {
        byte[] body = Convert.FromHexString(bodyHex);
        var wire = new List<byte>();
        int length = body.Length + 4;
        while (length >= 0x80)
        {
            wire.Add((byte)(length & 0x7f | 0x80));
            length >>= 7;
        }

        wire.Add((byte)length);
        wire.AddRange(body);
        using var source = new Aion2PacketCombatSource(Aion2Protocol.Load());
        source.Ingest(Segment(600, wire.ToArray()));
        var entities = (Aion2EntityDirectory)source.Entities;
        return entities.SeenProfileIds().Select(entities.SeenProfileOf).FirstOrDefault();
    }

    private static bool RunArenaUploadNamesScenario()
    {
        Console.WriteLine("[selftest] The players met in an arena are collected for the upload after the fight:");
        var dir = new Aion2EntityDirectory();
        DateTime t0 = new(2026, 10, 22, 19, 10, 0, DateTimeKind.Utc);
        dir.NoteZone(1010);
        dir.NoteMet("Hub", t0.AddSeconds(-60));
        dir.NoteMet("Opponent", t0.AddSeconds(2));      // announced just before the zone frame
        dir.NoteZone(60);
        dir.NoteArenaEntered(t0.AddSeconds(4));
        dir.NoteMet("Late", t0.AddSeconds(8));          // inside the arena
        var first = dir.ArenaNamesToUpload();
        bool collected = first.SetEquals(new[] { "Opponent", "Late" });
        dir.MarkArenaUploaded(new[] { "Opponent" });
        bool onceOnly = dir.ArenaNamesToUpload().SetEquals(new[] { "Late" });
        dir.NoteMet("Opponent", t0.AddMinutes(5));      // met again in a new fight
        bool again = dir.ArenaNamesToUpload().Contains("Opponent");
        bool zones = Aion2Zones.IsArena(60) && Aion2Zones.IsArena(61) && Aion2Zones.IsArena(62) && !Aion2Zones.IsArena(1010);
        Console.WriteLine($"  -> the opponent and a late arrival are collected, a hub player is not: {collected}");
        Console.WriteLine($"  -> a player sent is not sent again, but is after a new fight: {onceOnly && again}");
        Console.WriteLine($"  -> zones 60, 61 and 62 are arenas, a city is not: {zones}");
        return collected && onceOnly && again && zones;
    }

    private static bool RunArenaRefillScenario()
    {
        Console.WriteLine("[selftest] The arena's refills between rounds are no damage:");
        bool refills = Aion2SkillNames.IsNonDamageEffect(1900908) && Aion2SkillNames.IsNonDamageEffect(1900910) && Aion2SkillNames.IsNonDamageEffect(1900911) && Aion2SkillNames.IsNonDamageEffect(5002001) && Aion2SkillNames.IsNonDamageEffect(5009009);
        bool realDamage = !Aion2SkillNames.IsNonDamageEffect(1900906) && !Aion2SkillNames.IsNonDamageEffect(11010340);
        Console.WriteLine($"  -> the three refill skills are effects, the arena's own damage skill and a Gladiator skill are not: {refills && realDamage}");
        return refills && realDamage;
    }

    private static bool RunSeenStatsScenario()
    {
        Console.WriteLine("[selftest] Other players' level, gear score, combat power and worn pieces (frames of 2026-10-22, checked against their NC profiles):");
        // keuno (Assassin, 1v1 arena): NC says combat power 138,016, +15/2 dagger, +10 armour
        Aion2SeenProfile? keuno = SeenFromFrame("453683120320a40107056b65756e6f12000000010200d21066d8c2a778da4500a018450000874300c001e3ae01e3ae01120f0000120f00000000000000000000301e0200301e020000000000f049020001000000a0860100a086010029070a0029070a000125d1cc010465d1018babc60026052b01000000002605074368616c6465610100010000000000000000000000000000001011110dc4c901ffffffffffffffff8075d52abb03000083120100e2d522480e5ef2c700e402461014844e00003203fe1801000000b299a67da201000006ffff7f7fffff7f7fffff7f7f112c21082f08ffffffffffffffff8075d52abb030000831211e2d522480e5ef2c700e40246112d41a93608ffffffffffffffff8075d52abb03000083120de2d522480e5ef2c700e40246112ee1fa2b08ffffffffffffffff8075d52abb03000083120fe2d522480e5ef2c700e40246112f81812d08ffffffffffffffff8075d52abb030000831212e2d522480e5ef2c700e402461130c18e3008ffffffffffffffff8075d52abb030000831211e2d522480e5ef2c700e40246113161153208ffffffffffffffff8075d52abb030000831211e2d522480e5ef2c700e402461132019c3308ffffffffffffffff8075d52abb03000083121000e2d522480e5ef2c700e402461133a1223508ffffffffffffffff8075d52abb030000831211e2d522480e5ef2c700e402461134e12f3808ffffffffffffffff8075d52abb030000831210e2d522480e5ef2c700e40246113581b63908ffffffffffffffff8075d52abb03000083120fe2d522480e5ef2c700e4024611361227000088130000000000008698ab64a10100008312011066d8c2a778da4500a018451137fdea2101ffffffffffffffff8075d52abb0300008312011066d8c2a778da4500a018451138ae250000ffffffffffffffff8075d52abb0300008312011066d8c2a778da4500a0184511390ceb21018813000000000000ea98ab64a10100008312011066d8c2a778da4500a018450ff180930611010000000000000000eebf6d99000003b869300100000000000000000ec561890c0a0200000000000000009bd9630200030000000000000000000000000e65e88a0c0a030000000000000000ec0000000000030000000000000000000000000e8554860c0a04000000000000000099d9630200030000000000000000000000000e25db870c0a050000000000000000ee9ad9630200030000000000000000000000000e056f8c0c0a0600000000000000009dd9630200030000000000000000000000000ea5f58d0c0a070000000000000000ce9ed9630200030000000000000000000000000e457c8f0c0a0800000000000000000000000000030000000000000000000000000e83357c120a090000000000000000ee0000000000030000000000000000000000000e25bc7d120a0a00000000000000000000000000030000000000000000000000000e25bc7d120a0b0000000000000000ee0000000000030000000000000000000000000e00000000000c00000000000000000000000000000e00000000000d0000000000000000ee0000000000000e00000000000e00000000000000000000000000000e00000000000f00000000000000000e0000000000000e0199a502000000260505cd003e030000ce0048f4ffffd00099010000d60032000000270248f4ffff2d00000000000000050a0000de020c6464646464645064646464502396006464646464648c64646464646464646464646464646e6e6464646464646464963d6464648c646464646464646464646464646464646464646464646464646464646464646464646464646464646464642a6464646400c8676464646480686565000000000000646464647c6866184b7123130e5745313c3c3c64e3dfdfffffff0000591c1c591c1c6702020202020228286f0000008c1e1d8b6e5c46651f0400b40068ff858564006465860000327800708484846e6f00652205008c000065000000a10000007184848470c800006e84848470c80065000000aa000065410f0fb4008c65300000c8008c0070ffffff6fc8006500000000650000007d646465a973506a6434376464646465703b349b632c2d1aa165ffffff0000c8ffffff0000c8656f7465656587bf05000000025e8c64681e6520130d65210000000000000000000000000000000000000000000224f4cb1f700400000f000000201b02000000000000");
        bool keunoNumbers = keuno is { Level: 45, ItemLevel: 2565, CombatPower: 138016 };
        bool keunoGear = keuno?.Worn is { Count: 11 } w && w[0].ItemId == 110330097 && w[0].EnchantTotal == 17 && w[1].ItemId == 210330053 && w[1].EnchantTotal == 10;
        // Flyer (Spiritmaster, 1v1 arena): the combat power sits at another place of a longer frame
        Aion2SeenProfile? flyer = SeenFromFrame("4536bd250100a2030705466c79657216000000010280d219ead9c5b010904200e0734500000000000001848901848901120c0000120c00000000000000000000945002009450020000000000f049020001000000a0860100a086010030390a0030390a000100000001084ecb016cecd2011527a800240510111021c4c901ffffffffffffffff8075d52abb030000bd2501001db7ab47b9b603c7004e9346111135c4c901ffffffffffffffff8075d52abb030000bd25011db7ab47b9b603c7004e93461014d5475101e093040000000000c3379b64a101000001ffff7f7fffff7f7fffff7f7f1015273c5101e09304000000000023289b64a101000001ffff7f7fffff7f7fffff7f7f10163b3c5101e093040000000000f32f9b64a101000001ffff7f7fffff7f7fffff7f7f1017844e000014d90f1901000000b299a67da201000008ffff7f7fffff7f7fffff7f7f1131815ffd09ffffffffffffffff8075d52abb030000bd250f1db7ab47b9b603c7004e93461132017a030affffffffffffffff8075d52abb030000bd25081db7ab47b9b603c7004e934611334152fa09ffffffffffffffff8075d52abb030000bd2511001db7ab47b9b603c7004e9346113461bef509ffffffffffffffff8075d52abb030000bd25101db7ab47b9b603c7004e934611350145f709ffffffffffffffff8075d52abb030000bd25121db7ab47b9b603c7004e93461136a1cbf809ffffffffffffffff8075d52abb030000bd25091db7ab47b9b603c7004e93461137e1d8fb09ffffffffffffffff8075d52abb030000bd250f1db7ab47b9b603c7004e9346113821e6fe09ffffffffffffffff8075d52abb030000bd25061db7ab47b9b603c7004e93461139c16c000affffffffffffffff8075d52abb030000bd25111db7ab47b9b603c7004e9346113a61f3010affffffffffffffff8075d52abb030000bd250e1db7ab47b9b603c7004e93460fa314980612010000000000000000ce000000000003ba69300100000000000000000ec561890c0a0200000000000000000000000000030000000000000000000000000e65e88a0c0c030000000000000000ec0000000000030000000000000000000000000e8554860c0a040000000000000000a521ca0100030000000000000000000000000e25db870c0a050000000000000000ceb6c5ca0100030000000000000000000000000e046f8c0c0a06000000000000000099cf620200030000000000000000000000000ea5f58d0c0a070000000000000000ce8acdca0100030000000000000000000000000e457c8f0c0a080000000000000000fb67ca0100030000000000000000000000000e83357c120a090000000000000000ee0000000000030000000000000000000000000e25bc7d120a0a00000000000000000000000000030000000000000000000000000e25bc7d120a0b0000000000000000ee0000000000030000000000000000000000000e00000000000c00000000000000000000000000000e00000000000d0000000000000000ee0000000000000e00000000000e00000000000000000000000000000e00000000000f00000000000000001e0000000000000e287002000000240505cd00e10b0000ce0060f0ffffd0007a010000d60032000000270248f4ffff2d00000000000000450a000046000000de020c64156464641864002f00660064c8006464640000006464640000640064646464646464643564646464646464646464646464646464646464646464646464646464646464646464646464646464646464646464646464646464646464646464646464646400c8ac646464645f5f6565000000000000646464827c666613161a342c591c202654489064ffffffffffff0000591c1c591c1c65020202020202332f6b000000643248a049679868120701830067cd7e663d006467670c287165006e8484846e6f00683d151571000067000000790000006f8484846e6f26006e7e7e7e6f6fc86c000000c80000663d0e00330065653c100b8e00c8006e8383836f6f53666519054169150a067d64646512191b6a6434376464646465703b349e7d2626658c6511162bc83c64807053c8a164656565656565657602050a5f200e6464651e6520130d652100000000000000000000000000000000000000000026f4cb1ff10300000d0000003d2e02000000000000");
        bool flyerNumbers = flyer is { Level: 45, ItemLevel: 2629, CombatPower: 142909 };
        Console.WriteLine($"  -> level 45, gear score 2565 and combat power 138016 read: {keunoNumbers}");
        Console.WriteLine($"  -> eleven pieces, dagger with 17 (15 + 2 excess) and helm with 10: {keunoGear}");
        Console.WriteLine($"  -> the longer frame gives 45, 2629 and 142909: {flyerNumbers}");
        return keunoNumbers && keunoGear && flyerNumbers;
    }

    private static bool RunEqualizedArenaScenario()
    {
        Console.WriteLine("[selftest] Players first met in the 10 against 10 arena go online with name only:");
        var dir = new Aion2EntityDirectory();
        DateTime t0 = new(2026, 10, 22, 19, 38, 0, DateTimeKind.Utc);
        dir.NoteZone(1010);
        dir.NoteMet("Team", t0.AddSeconds(15));       // announced two seconds before the zone frame
        dir.NoteMet("Hub", t0);                       // a hub player seen long before
        dir.NoteZone(62);
        dir.NoteEqualizedArenaEntered(t0.AddSeconds(17));
        dir.NoteMet("Red", t0.AddSeconds(23));        // announced inside the arena
        bool marked = dir.MetInEqualizedArena("Team") && dir.MetInEqualizedArena("Red") && !dir.MetInEqualizedArena("Hub");
        dir.NoteZone(1010);
        dir.NoteMet("Red", t0.AddMinutes(30));        // seen again at home: the real data of him can go online
        bool cleared = !dir.MetInEqualizedArena("Red") && dir.MetInEqualizedArena("Team");
        AionDPS.Upload.ProfileUpload plain = AionDPS.Ui.UploadCoordinator.NameOnlyProfile();
        bool empty = plain.Level is null && plain.ClassId is null && plain.Gear.Count == 0 && plain.Skills.Count == 0 && plain.Daevanion.Count == 0 && plain.GearScore is null;
        Console.WriteLine($"  -> met in the arena marked (before the zone frame and inside), a hub player not: {marked}");
        Console.WriteLine($"  -> seen again outside the arena unmarked: {cleared}");
        Console.WriteLine($"  -> the profile that goes online has no level, class, gear, skills or boards: {empty}");
        return marked && cleared && empty;
    }

    private static bool RunUploadSpawnMaxScenario()
    {
        Console.WriteLine("[selftest] Upload model carries bossSpawnMaxHp:");
        var withValue = new EncounterUploadRequest("1", "Raur", DateTime.UtcNow, DateTime.UtcNow, new List<ParticipantUpload>(), "fp", null, BossMaxHp: 1000, BossSpawnMaxHp: 5_220_000);
        var without = withValue with { BossSpawnMaxHp = null };
        var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };
        string a = JsonSerializer.Serialize(withValue, options);
        string b = JsonSerializer.Serialize(without, options);
        bool ok = a.Contains("\"bossSpawnMaxHp\":5220000") && a.Contains("\"bossMaxHp\":1000") && !b.Contains("bossSpawnMaxHp");
        Console.WriteLine($"  -> serialised as bossSpawnMaxHp, bossMaxHp unchanged, null stays null: {ok}");
        return ok;
    }

    private static bool RunRestartSnapshotScenario()
    {
        Console.WriteLine("[selftest] Session survives a client restart (snapshot file):");
        string path = Path.Combine(Path.GetTempPath(), "aiondps-selftest-" + Guid.NewGuid().ToString("N") + History.SessionFile.Extension);
        try
        {
            // The old process knew who is who ...
            var before = new Aion2EntityDirectory();
            before.Register(5875, "Aahz");
            before.NoteClass(5875, "Gladiator");
            before.RegisterNpc(30410, 2300104);
            before.SetGuild(5875, "Akatsuki");
            before.NoteServerOfName("Aahz", 1304);
            before.NotePartyPower("Aahz", 272_501, DateTime.Now);
            before.SetSummonOwner(164286, 5875);
            before.Register(16367, "Kaelith"); // a map change gave him another number on the way
            before.Register(7180, "Kaelith");
            before.NoteSpawned(30411);
            before.RegisterNpc(30411, 2300709);
            var events = new List<DamageEvent> { new(DateTime.Now, 5875, 30410, 1234, IsHeal: false, Skill: "Rending Blow") };
            History.SessionFile.Save(path, events, new List<AvoidEvent>(), new List<KillEvent>(), new Dictionary<int, string> { [5875] = "Aahz" }, before.Snapshot());

            // ... the new one starts empty and takes it over from the file.
            var loaded = History.SessionFile.Load(path);
            var after = new Aion2EntityDirectory();
            after.RestoreFrom(loaded.Directory!);
            bool eventsBack = loaded.Events.Count == 1 && loaded.Events[0].Amount == 1234;
            bool named = after.NameFor(5875) == "Aahz" && after.ClassOf(5875) == "Gladiator" && after.GuildOf(5875) == "Akatsuki";
            bool boss = after.NameFor(30410) == "Enhanced Harcon" && after.BossNpcIdOf(30410) == 2300104;
            bool rest = after.ServerIdOf(5875) == 1304 && after.CombatPowerOfName("Aahz") == 272_501;
            bool summons = after.SummonOwnerOf(164286) == 5875;
            bool current = after.NameFor(7180) == "Kaelith" && after.GetOrAssignId("Kaelith") == 7180;
            bool monster = after.IsKnownMonster(30411) && after.MonsterNameFor(30411) is { Length: > 0 };

            // What the live stream already knows wins over the snapshot.
            var live = new Aion2EntityDirectory();
            live.Register(5875, "Someone");
            live.RestoreFrom(loaded.Directory!);
            bool liveWins = live.NameFor(5875) == "Someone";

            // Closed by hand, another character logged in, started again: the others are known, who the own one is comes from the game (these frames go to him alone).
            before.LocalPlayerId = 5875;
            var reopened = new Aion2EntityDirectory();
            reopened.RestoreFrom(before.Snapshot(ownToo: false));
            for (int i = 0; i < 10; i++)
            {
                reopened.NoteDetailedStats(9001);
            }

            bool otherOwn = reopened.LocalPlayerId == 9001 && reopened.NameFor(5875) != "Aahz" && reopened.NameFor(7180) == "Kaelith";
            Console.WriteLine($"  -> events come back: {eventsBack}");
            Console.WriteLine($"  -> names, classes and legion come back: {named}");
            Console.WriteLine($"  -> a recognised boss keeps its name: {boss}");
            Console.WriteLine($"  -> server and combat power come back: {rest}");
            Console.WriteLine($"  -> what a summon does stays with its owner: {summons}");
            Console.WriteLine($"  -> a player who got another number on the way is known under the current one: {current}");
            Console.WriteLine($"  -> a monster stays a monster with its name: {monster}");
            Console.WriteLine($"  -> what the live stream already knows wins: {liveWins}");
            Console.WriteLine($"  -> another character logged in while the program was closed is the own one, the others keep their names: {otherOwn}");
            return eventsBack && named && boss && rest && summons && current && monster && liveWins && otherOwn;
        }
        finally
        {
            try { File.Delete(path); } catch (IOException) { }
        }
    }

    private static bool RunAion2SeenProfileScenario()
    {
        Console.WriteLine("[selftest] Aion 2 other players' profile (class, faction, visible gear):");
        byte[] body = Convert.FromHexString("4536fc3e0320a0010707496363617275732100000000000000000000e0f9460fde489b06000100000000000000000000000000030000000000000000000000000eb888890c000200000000000000005758ca010003000000000000000000000000dd0e5e0f8b0c000300000000000000005858ca0100030000000000000000000000000e7e7b860c000400000000000000005558ca010003000000000000000000000000dd0e1702880c000500000000000000000000000000030000000000000000000000000ef7958c0c00060000000000000000000000000003000000000000000000000000dd0e981c8e0c000700000000000000000000000000030000000000000000000000000e3ea38f0c00080000000000000000ab21ca010003000000000000000000000000dd0e7e5c7c12000900000000000000000000000000030000000000000000000000000e18e37d12000a0000000000000000000000000003000000000000000000000000dd0e18e37d12000b00000000000000000000000000030000");
        var wire = new List<byte>();
        int length = body.Length + 4;
        while (length >= 0x80)
        {
            wire.Add((byte)(length & 0x7f | 0x80));
            length >>= 7;
        }

        wire.Add((byte)length);
        wire.AddRange(body);

        Aion2Protocol protocol = Aion2Protocol.Load();
        using var source = new Aion2PacketCombatSource(protocol);
        source.Ingest(Segment(600, wire.ToArray()));
        var entities = (Aion2EntityDirectory)source.Entities;
        Aion2SeenProfile? seen = entities.SeenProfileOf(8060);
        string? name = entities.NameFor(8060);
        bool named = name == "Iccarus";
        bool classFaction = seen is { ClassId: 8, ClassBits: 1 };
        var gear = seen?.Gear.Select(g => Aion2ItemCatalog.Find(g.ItemId)?.Name).ToList() ?? new List<string?>();
        bool items = gear.Count == 11 && gear[0] == "Drifter Staff" && gear[1] == "Judicator Helm" && gear[10] == "Judicator Earrings";
        Console.WriteLine($"  -> player named Iccarus: {named}");
        Console.WriteLine($"  -> class id 8 and class bits 1 read from the class code: {classFaction}");
        Console.WriteLine($"  -> eleven visible items (Drifter Staff ... Judicator Earrings): {items}");
        return named && classFaction && items;
    }

    private static bool RunNetworkStatsScenario()
    {
        Console.WriteLine("[selftest] Network analysis (ping from acknowledgements, retransmissions, gaps):");
        string logFile = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "aiondps-selftest-network.log");
        NetworkLog.PathOverride = logFile; // the test must not write to the real log
        System.IO.File.Delete(logFile);
        NetworkStats.Reset();
        DateTime t0 = DateTime.Now.AddSeconds(-3);
        const string server = "10.0.0.1:13328", client = "192.168.0.2:50000";
        TcpSegment Up(DateTime at, uint seq, int length) => new(at, client, server, seq, new byte[length], false);
        TcpSegment Down(DateTime at, uint seq, int length, uint ack) => new(at, server, client, seq, new byte[length], true, ack);

        NetworkStats.Note(Up(t0, 5000, 100));
        NetworkStats.Note(Down(t0.AddMilliseconds(40), 9000, 0, 5100)); // a bare acknowledgement: 40 ms
        NetworkStats.Note(Up(t0.AddSeconds(1), 5100, 50));
        NetworkStats.Note(Down(t0.AddSeconds(1).AddMilliseconds(60), 9000, 200, 5150)); // data carrying the acknowledgement: 60 ms
        NetworkStats.Note(Up(t0.AddSeconds(1.5), 5100, 50)); // the client repeats a segment: no sample, one retransmission
        NetworkStats.Note(Down(t0.AddSeconds(2), 9000, 200, 5150)); // the server repeats one
        NetworkStats.Note(Down(t0.AddSeconds(2.1), 9300, 100, 5150)); // 9200 was expected: a gap

        NetworkSnapshot snap = NetworkStats.Snapshot();
        bool ping = snap.PingMinMs is { } min && Math.Abs(min - 40) < 0.5 && snap.PingMaxMs is { } max && Math.Abs(max - 60) < 0.5 && snap.PingAverageMs is { } avg && Math.Abs(avg - 50) < 0.5;
        bool loss = snap.Retransmissions == 2 && snap.Gaps == 1;
        bool connection = snap.Connected && snap.Server == server && snap.Switches == 0 && snap.Reconnects == 0;
        Console.WriteLine($"  -> ping min/avg/max 40/50/60 ms from the acknowledgements: {ping}");
        Console.WriteLine($"  -> retransmissions (client and server) and gap counted: {loss}");
        Console.WriteLine($"  -> game connection recognised: {connection}");

        // another server a moment later is a switch (an instance), the same server again a reconnect
        NetworkStats.Note(new TcpSegment(t0.AddSeconds(2.5), "10.0.0.9:13328", "192.168.0.2:50001", 1, new byte[10], true, 0));
        NetworkStats.Note(new TcpSegment(t0.AddSeconds(2.6), "10.0.0.9:13328", "192.168.0.2:50002", 1, new byte[10], true, 0));
        NetworkSnapshot after = NetworkStats.Snapshot();
        bool switches = after.Switches == 1 && after.Reconnects == 1;
        Console.WriteLine($"  -> another server counts as a switch, the same server again as a reconnect: {switches}");
        NetworkStats.Reset();

        // a busy connection that goes silent for 6 s and then comes back is one stall; the log goes to a temporary file
        DateTime t1 = DateTime.Now.AddSeconds(-30);
        uint serverSeq = 1000;
        for (int i = 0; i < 60; i++)
        {
            NetworkStats.Note(Down(t1.AddMilliseconds(i * 100), serverSeq, 20, 0));
            serverSeq += 20;
        }

        NetworkStats.Note(Up(t1.AddSeconds(7), 7000, 40));
        NetworkStats.Note(Down(t1.AddSeconds(12), serverSeq, 20, 7040));
        serverSeq += 20;
        NetworkStats.Note(Down(t1.AddSeconds(12.5), serverSeq, 20, 7040));
        serverSeq += 20;
        NetworkStats.Note(Down(t1.AddSeconds(14), serverSeq, 20, 7040)); // more than a second after the stall: closes the count
        NetworkSnapshot stalled = NetworkStats.Snapshot();
        bool stall = stalled.StallCount == 1 && Math.Abs(stalled.LongestStallSeconds - 6.1) < 0.2 && stalled.LastStallVerdict is null;
        string written = System.IO.File.Exists(logFile) ? System.IO.File.ReadAllText(logFile) : "";
        bool logged = written.Contains("STALL 6.1 s") && written.Contains("the client sent 1 segments")
            && written.Contains("STALL detail:") && written.Contains("the client sent 40 bytes") && written.Contains("no receive window closed")
            && written.Contains("STALL after: in the first second the server sent 2 segments, 40 bytes");
        Console.WriteLine($"  -> a 6 s silence of the server on a busy connection is one stall: {stall}");
        Console.WriteLine($"  -> the stall is written to the network log with what the client did meanwhile: {logged}");
        NetworkLog.PathOverride = null;
        System.IO.File.Delete(logFile);
        NetworkStats.Reset();
        return ping && loss && connection && switches && stall && logged;
    }

    private static bool RunTcpReassemblerScenario()
    {
        Console.WriteLine("[selftest] TCP reassembly + frame cutting (synthetic 2-byte-length frames):");
        byte[] a = Frame(1, 0xAA, 0xBB, 0xCC, 0xDD);
        byte[] b = Frame(2, 0xEE, 0xFF);
        byte[] stream = a.Concat(b).ToArray();
        byte[] first = stream[..5];
        byte[] middle = stream[5..9];
        byte[] last = stream[9..];

        // The first segment seen defines where the stream starts (a capture always begins
        // mid-connection); reordering is only meaningful for what follows it.
        var reassembler = new TcpReassembler();
        bool firstAloneIncomplete = reassembler.Push(Segment(1000, first), TestLayout).Count == 0;
        // The middle segment is delayed: the last one has to wait for it.
        bool outOfOrderWaits = reassembler.Push(Segment(1009, last), TestLayout).Count == 0;
        IReadOnlyList<ReadOnlyMemory<byte>> frames = reassembler.Push(Segment(1005, middle), TestLayout);
        bool bothFramesCut = firstAloneIncomplete && frames.Count == 2 && frames[0].Span.SequenceEqual(a) && frames[1].Span.SequenceEqual(b);
        // A retransmission of the first segment changes nothing.
        bool retransmissionIgnored = reassembler.Push(Segment(1000, first), TestLayout).Count == 0 && reassembler.Retransmissions == 1;
        // A frame split across three tiny segments still comes out whole.
        byte[] c = Frame(3, 1, 2, 3, 4, 5, 6);
        int produced = 0;
        uint seq = 1000 + (uint)stream.Length;
        foreach (byte[] piece in new[] { c[..2], c[2..5], c[5..] })
        {
            produced += reassembler.Push(Segment(seq, piece), TestLayout).Count;
            seq += (uint)piece.Length;
        }
        bool splitFrameWhole = produced == 1 && reassembler.Frames == 3;

        Console.WriteLine($"  -> out-of-order segment waits for the gap: {outOfOrderWaits}");
        Console.WriteLine($"  -> both frames cut once the gap fills: {bothFramesCut}");
        Console.WriteLine($"  -> retransmission ignored and counted: {retransmissionIgnored}");
        Console.WriteLine($"  -> frame split over three segments comes out whole: {splitFrameWhole}");
        return outOfOrderWaits && bothFramesCut && retransmissionIgnored && splitFrameWhole;
    }

    private static bool RunTcpReassemblerPaddingScenario()
    {
        Console.WriteLine("[selftest] TCP reassembly: zero padding and TLS records between varint frames:");
        FrameLayout layout = Aion2Protocol.Load().FrameLayout;
        static byte[] Varint(byte opcodeLow, int bodyLength) => new byte[] { (byte)(bodyLength + 4 + 2), opcodeLow, 0x10 }.Concat(Enumerable.Repeat((byte)0x55, bodyLength)).ToArray();
        byte[] a = Varint(0x38, 6);
        byte[] b = Varint(0x36, 9);
        byte[] tls = new byte[] { 0x17, 0x03, 0x03, 0x00, 0x08 }.Concat(Enumerable.Repeat((byte)0xC3, 8)).ToArray();
        byte[] padding = new byte[] { 0, 0, 0 };

        var reassembler = new TcpReassembler();
        uint seq = 5000;
        int first = reassembler.Push(Segment(seq, a), layout).Count;
        seq += (uint)a.Length;
        byte[] rest = padding.Concat(tls).Concat(b).Concat(padding).Concat(a).ToArray();
        // the TLS record arrives split: the frame behind it must wait for it, not be lost in it
        int cut = padding.Length + 7;
        int second = reassembler.Push(Segment(seq, rest[..cut]), layout).Count;
        var frames = reassembler.Push(Segment(seq + (uint)cut, rest[cut..]), layout);
        bool ok = first == 1 && second == 0 && frames.Count == 2 && reassembler.TlsRecords == 1 && reassembler.Desyncs == 0
            && frames[0].Span.SequenceEqual(b[1..]) && frames[1].Span.SequenceEqual(a[1..]);
        Console.WriteLine($"  -> padding and a (split) TLS record skipped without a resync, frames intact: {ok}");
        return ok;
    }

    private static bool RunGameFlowDetectorScenario()
    {
        Console.WriteLine("[selftest] Game flow detector (keepalive 0E 00 36 names the game's port):");
        byte[] keepalive = { 0x0E, 0x00, 0x36, 0x01, 0x02 };
        byte[] other = { 0x16, 0x03, 0x03, 0x00, 0x20 };
        var now = new DateTime(2026, 10, 15, 20, 0, 0, DateTimeKind.Utc);
        var detector = new GameFlowDetector();
        bool noiseIgnored = !detector.Observe(443, other, now) && !detector.Observe(443, other, now) && !detector.Observe(443, other, now);
        bool twoAreNotEnough = !detector.Observe(14000, keepalive, now) && !detector.Observe(14000, keepalive, now.AddSeconds(1));
        bool thirdNamesThePort = detector.Observe(14000, keepalive, now.AddSeconds(2));
        var slow = new GameFlowDetector();
        bool tooSlowIsNoStream = !slow.Observe(9000, keepalive, now) && !slow.Observe(9000, keepalive, now.AddSeconds(20)) && !slow.Observe(9000, keepalive, now.AddSeconds(40));
        var mixed = new GameFlowDetector();
        bool portsCountApart = !mixed.Observe(1, keepalive, now) && !mixed.Observe(2, keepalive, now) && !mixed.Observe(3, keepalive, now);
        Console.WriteLine($"  -> other traffic ignored: {noiseIgnored}; two keepalives are not enough: {twoAreNotEnough}; the third names the port: {thirdNamesThePort}; too slow: {tooSlowIsNoStream}; ports counted apart: {portsCountApart}");
        return noiseIgnored && twoAreNotEnough && thirdNamesThePort && tooSlowIsNoStream && portsCountApart;
    }

    private static bool RunEffectAuraScenario()
    {
        Console.WriteLine("[selftest] Assist: a renewed short effect (a Chanter's mantra) is an aura, a timed effect is not:");
        var t0 = new DateTime(2026, 10, 14, 16, 55, 58, DateTimeKind.Utc);

        // a mantra: 2.4 s long, renewed every second - the end moves 1 s forward each time while the old end is still ahead
        DateTime? end = t0.AddSeconds(2.4);
        int renewals = 0;
        bool aura = false;
        for (int second = 1; second <= 3; second++)
        {
            DateTime now = t0.AddSeconds(second);
            DateTime next = now.AddSeconds(2.4);
            (renewals, aura) = EffectAura.Next(end, next, now, 2400, renewals, aura);
            end = next;
        }

        bool mantraIsAura = aura && renewals == 3;

        // a buff of 20 s that is simply running: the end never moves
        (int r2, bool a2) = EffectAura.Next(t0.AddSeconds(20), t0.AddSeconds(20), t0.AddSeconds(5), 20000, 0, false);
        (r2, a2) = EffectAura.Next(t0.AddSeconds(20), t0.AddSeconds(20), t0.AddSeconds(6), 20000, r2, a2);
        bool timedIsNot = !a2 && r2 == 0;

        // a 30 s buff re-cast twice stays an ordinary effect: too long to be an aura
        (int r3, bool a3) = (0, false);
        for (int i = 0; i < 3; i++)
        {
            DateTime now = t0.AddSeconds(10 * i);
            (r3, a3) = EffectAura.Next(now.AddSeconds(25), now.AddSeconds(35), now, 30000, r3, a3);
        }

        bool longRecastIsNot = !a3 && r3 == 3;

        // the effect ended and came back: the old end lies in the past, that is no renewal
        (int r4, bool a4) = EffectAura.Next(t0.AddSeconds(1), t0.AddSeconds(30), t0.AddSeconds(10), 2400, 0, false);
        bool comebackIsNot = r4 == 0 && !a4;

        Console.WriteLine($"  -> mantra renewed every second is an aura: {mantraIsAura}; a running timed effect is not: {timedIsNot}; a long re-cast is not: {longRecastIsNot}; coming back is no renewal: {comebackIsNot}");
        return mantraIsAura && timedIsNot && longRecastIsNot && comebackIsNot;
    }

    private static bool RunAion2ProtocolScenario()
    {
        Console.WriteLine("[selftest] Aion 2 protocol description + frame decoder:");
        Aion2Protocol shipped = Aion2Protocol.Load();
        bool shippedUncalibrated = shipped.IsCalibrated && shipped.FrameLayout.IsVarint && shipped.ServerPorts.Contains(13328);

        const string json = """
            {
              "calibrated": true,
              "gameVersion": "selftest",
              "serverPorts": [7777],
              "frame": { "lengthOffset": 0, "lengthSize": 2, "littleEndian": true, "lengthIncludesHeader": true, "headerSize": 4, "opcodeOffset": 2, "opcodeSize": 2, "maxFrameLength": 4096 },
              "opcodes": { "damage": [1], "nickname": [2], "session": [3], "kill": [4] },
              "fields": {
                "damage": { "sourceId": { "offset": 4, "size": 4 }, "targetId": { "offset": 8, "size": 4 }, "amount": { "offset": 12, "size": 4 }, "skillId": { "offset": 16, "size": 4 }, "flags": { "offset": 20, "size": 1, "mask": "0x01" } },
                "nickname": { "objectId": { "offset": 4, "size": 4 }, "name": { "offset": 8, "size": 0 } },
                "session": { "localPlayerId": { "offset": 4, "size": 4 } },
                "kill": { "victimId": { "offset": 4, "size": 4 }, "killerId": { "offset": 8, "size": 4 }, "victimIsPlayer": { "offset": 12, "size": 1 } }
              }
            }
            """;
        Aion2Protocol protocol = Aion2Protocol.FromJson(json);
        bool parsed = protocol.IsCalibrated && protocol.ServerPorts.SequenceEqual(new[] { 7777 })
            && protocol.FamilyOf(1) == OpcodeFamily.Damage && protocol.FamilyOf(2) == OpcodeFamily.Nickname && protocol.FamilyOf(99) == OpcodeFamily.Unknown;

        var entities = new Aion2EntityDirectory();
        var decoder = new Aion2FrameDecoder(protocol, entities);
        var ts = new DateTime(2026, 9, 22, 20, 0, 0, DateTimeKind.Utc);

        decoder.Decode(Frame(3, Int(4242)), ts);
        decoder.Decode(Frame(2, Int(4242).Concat(Utf16("Skeeve")).ToArray()), ts);
        decoder.Decode(Frame(2, Int(9001).Concat(Utf16("Ultimate Berk")).ToArray()), ts);
        DamageEvent[] hits = decoder.Decode(Frame(1, Int(4242).Concat(Int(9001)).Concat(Int(12345)).Concat(Int(11010000)).Concat(new byte[] { 0x01 }).ToArray()), ts).ToArray();
        DamageEvent[] unknown = decoder.Decode(Frame(99, 1, 2, 3), ts).ToArray();
        decoder.Decode(Frame(4, Int(9001).Concat(Int(4242)).Concat(new byte[] { 0 }).ToArray()), ts);

        bool localPlayer = entities.LocalPlayerId == 4242 && entities.IsLocalPlayer(4242) && entities.NameFor(4242) == "Skeeve";
        bool damageDecoded = hits.Length == 1 && hits[0].SourceObjectId == 4242 && hits[0].TargetObjectId == 9001 && hits[0].Amount == 12345 && hits[0].IsCritical && hits[0].Skill == "Rending Blow";
        bool unknownSkipped = unknown.Length == 0 && decoder.UnknownOpcodes == 1;
        var skillUses = decoder.DrainSkillUses();
        bool skillUseRaised = skillUses.Count == 1 && skillUses[0].Actor == "Skeeve";
        var kills = decoder.DrainKills();
        bool killDecoded = kills.Count == 1 && kills[0].VictimObjectId == 9001 && kills[0].KillerObjectId == 4242 && !kills[0].VictimIsPlayer;

        // The whole source, fed through Ingest as the capture would: same result, via the seam.
        using var source = new Aion2PacketCombatSource(protocol);
        byte[] wire = Frame(3, Int(7)).Concat(Frame(1, Int(7).Concat(Int(8)).Concat(Int(500)).Concat(Int(0)).Concat(new byte[] { 0 }).ToArray())).ToArray();
        source.Ingest(Segment(500, wire));
        CombatBatch batch = source.Poll(false);
        bool sourceDelivers = batch.Damage.Count == 1 && batch.Damage[0].Amount == 500 && source.Entities.IsLocalPlayer(7) && source.Capabilities.HasFlag(SourceCapabilities.ExactIds);

        Console.WriteLine($"  -> shipped opcodes.json is the calibrated varint layout (port 13328): {shippedUncalibrated}");
        Console.WriteLine($"  -> synthetic description parses (ports/opcode families): {parsed}");
        Console.WriteLine($"  -> session + nickname frames name the local player: {localPlayer}");
        Console.WriteLine($"  -> damage frame decodes ids/amount/skill/crit flag: {damageDecoded}");
        Console.WriteLine($"  -> unknown opcode skipped and counted: {unknownSkipped}");
        Console.WriteLine($"  -> skill use raised for the named actor: {skillUseRaised}");
        Console.WriteLine($"  -> kill frame decodes victim/killer: {killDecoded}");
        Console.WriteLine($"  -> Aion2PacketCombatSource delivers via Ingest/Poll: {sourceDelivers}");
        return shippedUncalibrated && parsed && localPlayer && damageDecoded && unknownSkipped && skillUseRaised && killDecoded && sourceDelivers;
    }

    private static byte[] Int(int value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
        return bytes;
    }

    private static byte[] Utf16(string text)
    {
        byte[] chars = Encoding.Unicode.GetBytes(text);
        var bytes = new byte[2 + chars.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, (ushort)text.Length);
        chars.CopyTo(bytes, 2);
        return bytes;
    }

    /// <summary>Skill names stay English in the data (they are uploaded and grouped by) and show in
    /// the UI language (the game's own French names), falling back to English.</summary>
    private static bool RunSkillNameLanguageScenario()
    {
        Console.WriteLine("[selftest] Aion 2 skill names in the UI language:");
        string before = Aion2SkillNames.Language;
        Aion2SkillNames.Language = "fr";
        string data = Aion2SkillNames.NameOf(15280000);
        string wind = Aion2SkillNames.Display(data);
        string barrier = Aion2SkillNames.Display(Aion2SkillNames.NameOf(15160000));
        Aion2SkillNames.Language = "en";
        string english = Aion2SkillNames.Display(data);
        Aion2SkillNames.Language = before;
        bool ok = data == "Bittercold Wind" && wind == "Vent glacial" && barrier == "Bouclier protecteur en acier" && english == "Bittercold Wind";
        Console.WriteLine($"  -> data stays \"{data}\"; shown fr \"{wind}\", \"{barrier}\"; en \"{english}\": {ok}");

        // every list of a German program shows the game's German name: a class skill its own (monsters have a "Shield Rush" and a "Flurry" too, named otherwise in German), an effect no skill explains,
        // and a hit the name of its very skill, also when its English name is just "Attack"
        Aion2SkillNames.Language = "de";
        string Hit(int id) => Aion2SkillNames.DisplayOf(new DamageEvent(DateTime.Now, 1, 2, 100, false, Aion2SkillNames.NameOf(id), SkillId: id));
        string[] lists = { Aion2SkillNames.Display("Shield Rush"), Aion2SkillNames.Display("Flurry"), Aion2SkillNames.Display(Aion2SkillNames.NameOf(1200000)), Aion2SkillNames.Display(Aion2SkillNames.NameOf(1200011)) };
        string[] hits = { Hit(1000570), Hit(1501380), Hit(1601520), Hit(19010000), Aion2SkillNames.DisplayOf(new DamageEvent(DateTime.Now, 1, 2, 100, false, "Fall damage")) };
        Aion2SkillNames.Language = before;
        bool german = lists.SequenceEqual(new[] { "Schildsturm", "Trefferserie", "Betäubung", "Blutung" }) && hits.SequenceEqual(new[] { "Hinterhalt", "Mehrfachschlag", "Illusionsschmetterling", "Trefferserie", "Fall damage" });
        Console.WriteLine($"  -> German lists: \"{string.Join("\", \"", lists)}\"; hits: \"{string.Join("\", \"", hits)}\": {german}");

        // a skill carries the name the game shows for it, also when its row points to the text of another id: the spirits' strikes 16001309 (earth) and 16001313 (wind) had each other's name
        // in every list and upload; what a skill's own effect is called stays (the burning of the Griffon Arrow), and so does a name of its own where the game only says "Attack"
        string Both(int id) => Aion2SkillNames.NameOf(id) + " = " + Aion2SkillNames.DisplayOf(id, "de");
        string[] game = { Both(16001309), Both(16001312), Both(16001313), Both(16001409), Both(14060037), Both(1218690), Both(1000570) };
        bool shown = game.SequenceEqual(new[]
        {
            "Earth Spirit: Colossal Stalk = Erdgeist: Riesenranke", "Earth Spirit: Colossal Stalk = Erdgeist: Riesenranke", "Wind Spirit: Storm = Windgeist: Sturm",
            "Earth Spirit: Colossal Stalk = Erdgeist: Riesenranke", "Crimson Flames = Rotglut", "Hunt Prey = Beutejagd", "Attack = Hinterhalt",
        });
        Console.WriteLine($"  -> the names the game shows: {string.Join("; ", game)}: {shown}");

        // a boss, a player without a name and a side are shown in the program's language, the fight itself keeps the English boss name and "Player #12"
        string program = LocalizationManager.Instance.Language;
        string[] In(string language)
        {
            LocalizationManager.Instance.Language = language;
            return new[] { ShownNames.Of("Talisra of the Void"), ShownNames.Of("Transcendent Bakarma"), ShownNames.Of("Player #12"), ShownNames.Of("Aahz"), ShownNames.Faction("Asmodian") };
        }

        string[] de = In("de"), ko = In("ko"), en = In("en");

        // the history keeps an ordinary monster under the name it had in the program's language of that day, and until 6 December a stay without a name under its number
        string Kept(string language)
        {
            LocalizationManager.Instance.Language = language;
            return string.Join(" | ", new[] { "Surveillance Device", "Überwachungsapparat", "0x00005BE4", "Unbekannter Gegner", "Talisra of the Void", "Ardent" }.Select(ShownNames.Boss)) + " | " + ShownNames.Of("Surveillance Device");
        }

        string keptDe = Kept("de"), keptKo = Kept("ko");
        bool history = keptDe == "Überwachungsapparat | Überwachungsapparat | Unbekannter Gegner | Unbekannter Gegner | Talisra der Leere | Ardent | Surveillance Device"
            && keptKo == "감시 장치 | 감시 장치 | 알 수 없는 적 | 알 수 없는 적 | 공허의 탈리스라 | Ardent | Surveillance Device";
        LocalizationManager.Instance.Language = program;
        Console.WriteLine($"  -> monsters of the history in the program's language, whatever it was then (a name that can be a player's stays): {keptDe}: {history}");
        bool named = de.SequenceEqual(new[] { "Talisra der Leere", "Transzendierter Bakarma", "Spieler #12", "Aahz", "Asmodier" })
            && ko.SequenceEqual(new[] { "공허의 탈리스라", "초월한 바카르마", "플레이어 #12", "Aahz", "마족" })
            && en.SequenceEqual(new[] { "Talisra of the Void", "Transcendent Bakarma", "Player #12", "Aahz", "Asmodians" });
        Console.WriteLine($"  -> bosses, unnamed players and sides in the program's language: {string.Join("; ", de)}: {named}");
        return ok && german && shown && named && history;
    }

    /// <summary>Lengths of time, days and distances read as in the program's language, whichever window shows them.</summary>
    private static bool RunTimeTextScenario()
    {
        Console.WriteLine("[selftest] Times, days and distances in the program's language:");
        string program = LocalizationManager.Instance.Language;
        var day = new DateTime(2026, 12, 28, 14, 5, 0);
        string[] In(string language)
        {
            LocalizationManager.Instance.Language = language;
            return new[]
            {
                TimeText.Duration(new TimeSpan(2, 5, 30)), TimeText.Duration(TimeSpan.FromSeconds(89.2)), TimeText.Duration(TimeSpan.FromSeconds(-3)),
                TimeText.HoursMinutes(new TimeSpan(2, 5, 30)), TimeText.HoursMinutes(TimeSpan.FromSeconds(20)), TimeText.Clock(new TimeSpan(1, 23, 0)), TimeText.Clock(TimeSpan.FromMinutes(42)), TimeText.Clock(TimeSpan.FromSeconds(30)),
                TimeText.Day(day), TimeText.DayAndYear(day), DistanceText.Of(340), DistanceText.Of(2000),
            };
        }

        var expected = new (string Language, string[] Texts)[]
        {
            ("de", new[] { "2 h 05 min 30 s", "1 min 30 s", "0 s", "2 h 05 min", "1 min", "1:23 h", "42 min", "0:30 min", "Mo, 28. Dezember", "Mo, 28. Dezember 2026", "340 m", $"{2:0.0} km" }),
            ("en", new[] { "2 h 05 min 30 s", "1 min 30 s", "0 s", "2 h 05 min", "1 min", "1:23 h", "42 min", "0:30 min", "Mon, December 28", "Mon, December 28, 2026", "340 m", $"{2:0.0} km" }),
            ("ru", new[] { "2 ч 05 мин 30 с", "1 мин 30 с", "0 с", "2 ч 05 мин", "1 мин", "1:23 ч", "42 мин", "0:30 мин", "пн, 28 декабря", "пн, 28 декабря 2026 г.", "340 м", $"{2:0.0} км" }),
            ("ja", new[] { "2時間05分30秒", "1分30秒", "0秒", "2時間05分", "1分", "1時間23分", "42分", "0分30秒", "12月28日 (月)", "2026年12月28日月曜日", "340 m", $"{2:0.0} km" }),
            ("ko", new[] { "2시간 05분 30초", "1분 30초", "0초", "2시간 05분", "1분", "1시간 23분", "42분", "0분 30초", "12월 28일 (월)", "2026년 12월 28일 월요일", "340 m", $"{2:0.0} km" }),
        };
        bool ok = true;
        foreach (var (language, texts) in expected)
        {
            string[] shown = In(language).Select(t => string.Concat(t.Select(c => char.IsWhiteSpace(c) ? ' ' : c))).ToArray(); // a narrow or fixed space of Windows ("2026 г.") counts as a space
            bool same = shown.SequenceEqual(texts);
            ok &= same;
            Console.WriteLine($"  -> {language}: {string.Join(" | ", shown)}: {same}");
        }

        LocalizationManager.Instance.Language = program;
        return ok;
    }

    private static bool RunClassCatalogScenario()
    {
        Console.WriteLine("[selftest] Class catalog:");
        bool roster = ClassCatalog.Classes.Count == 9 && ClassCatalog.IsKnownClass("Spiritmaster") && !ClassCatalog.IsKnownClass("Elementalist");
        bool abbreviations = ClassCatalog.Abbreviation("Spiritmaster") == "SM" && ClassCatalog.Abbreviation("Templar") == "TPL";
        Console.WriteLine($"  -> nine classes incl. Spiritmaster, the old name Elementalist is unknown: {roster}");
        Console.WriteLine($"  -> badge abbreviations match the website's: {abbreviations}");
        return roster && abbreviations;
    }

    private static bool RunHotkeyBindingScenario()
    {
        Console.WriteLine("[selftest] Global hotkey bindings:");
        var defaults = new MeterSettings();
        bool roundTrip = new[] { defaults.HotkeyDesigner, defaults.HotkeyAllOverlays, defaults.HotkeyPause, defaults.HotkeyCopyDamage, defaults.HotkeyClear }
            .All(text => !Ui.HotkeyBinding.Parse(text).IsEmpty && Ui.HotkeyBinding.Parse(text).ToString() == text);
        bool needsModifier = Ui.HotkeyBinding.Parse("H").IsEmpty && Ui.HotkeyBinding.Parse("Ctrl+").IsEmpty && Ui.HotkeyBinding.Parse("").IsEmpty;
        bool parsesModifiers = Ui.HotkeyBinding.Parse("ctrl+shift+F9") is { Ctrl: true, Shift: true, Alt: false } b && b.Key == System.Windows.Input.Key.F9;
        Console.WriteLine($"  -> the default bindings read back as written: {roundTrip}");
        Console.WriteLine($"  -> a key without a modifier, or nothing, is no binding: {needsModifier}");
        Console.WriteLine($"  -> modifiers and keys parse whatever the case: {parsesModifiers}");
        return roundTrip && needsModifier && parsesModifiers;
    }

    private static bool RunSettingsMigrationScenario()
    {
        Console.WriteLine("[selftest] Settings written by earlier versions:");
        // Files from the versions that also tracked classic Aion still carry fields this build no
        // longer has; they must load (the unknown ones are ignored) and keep what is still used.
        var old = JsonSerializer.Deserialize<MeterSettings>("""{"Theme":"Dark","Game":"aion","Characters":[{"Name":"Old","ClassName":"Cleric"}],"AionInstallFolder":"D:\\Aion","ShowShareBars":false,"Aion2CharacterName":"Aahz"}""")!;
        bool loads = old.Theme == "Dark" && !old.ShowShareBars && old.Aion2CharacterName == "Aahz";
        string written = JsonSerializer.Serialize(old);
        bool noClassicFields = !written.Contains("AionInstallFolder") && !written.Contains("Characters");
        Console.WriteLine($"  -> an old file loads and keeps the fields still in use: {loads}");
        Console.WriteLine($"  -> classic Aion fields are dropped when saved again: {noClassicFields}");
        return loads && noClassicFields;
    }
}
