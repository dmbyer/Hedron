using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace Hedron.Tests.Playtest
{
    /// <summary>
    /// Writes a minimal generic world to a temp directory for playtest-world tests: a start room
    /// (with a shopkeeper selling one item, and a found item on a short respawn) linked east to a
    /// yard holding a hostile creature (and, for PT-2, a band-1 wolf strong enough to award kill XP) on a
    /// short respawn, and east of the yard a pit holding a much
    /// stronger band-3 creature (PT-2: the walker's seekDeath phase). Functional names only — no setting.
    /// </summary>
    public sealed class PlaytestFixtureContent : IDisposable
    {
        public const string StartRoomId = "room.fx.start";
        public const string YardRoomId = "room.fx.yard";
        public const string MobId = "mob.fx.rat";
        public const string ShopkeeperId = "mob.fx.keeper";
        public const string StockItemId = "item.fx.stick";
        public const string FoundItemId = "item.fx.pebble";
        public const string PitRoomId = "room.fx.pit";
        public const string BruteId = "mob.fx.brute";
        public const string WolfId = "mob.fx.wolf";

        /// <summary>The found item's respawn delay; with the 2000 ms heartbeat that is 3 steps.</summary>
        public const int FoundItemRespawnSeconds = 6;

        public PlaytestFixtureContent()
        {
            Directory = Path.Combine(Path.GetTempPath(), "hedron-playtest-fixture", Guid.NewGuid().ToString("N"));
            Write("world.yaml", """
                schemaVersion: 1
                startingRoomId: room.fx.start
                """);
            Write("areas/area.fx.yaml", """
                schemaVersion:
                id: area.fx
                name: Fixture
                description: A fixture area.
                respawnRate: 0
                pvp: false
                rooms:
                - room.fx.start
                - room.fx.yard
                - room.fx.pit
                aspectAffinities:
                """);
            Write("rooms/room.fx.start.yaml", $"""
                schemaVersion:
                id: room.fx.start
                name: Start Room
                description: The fixture start room. A shop counter stands here.
                areaId: area.fx
                x: 0
                y: 0
                z: 0
                exits:
                  East: room.fx.yard
                spawnRules:
                - id: mob.fx.keeper
                  blueprintId: mob.fx.keeper
                  count: 1
                  respawnDelaySeconds: 300
                - id: item.fx.pebble
                  blueprintId: item.fx.pebble
                  count: 1
                  respawnDelaySeconds: {FoundItemRespawnSeconds}
                """);
            Write("rooms/room.fx.yard.yaml", """
                schemaVersion:
                id: room.fx.yard
                name: Yard
                description: The fixture yard. Something small moves in the grass.
                areaId: area.fx
                x: 1
                y: 0
                z: 0
                exits:
                  West: room.fx.start
                  East: room.fx.pit
                spawnRules:
                - id: mob.fx.rat
                  blueprintId: mob.fx.rat
                  count: 1
                  respawnDelaySeconds: 6
                - id: mob.fx.wolf
                  blueprintId: mob.fx.wolf
                  count: 1
                  respawnDelaySeconds: 6
                """);
            Write("mobs/mob.fx.wolf.yaml", """
                blueprintId: mob.fx.wolf
                name: a training wolf
                description: A training wolf, an even match for a new character.
                keywords:
                - wolf
                type: Creature
                level: 0
                maxHp: 1880
                mind: 40
                body: 160
                spirit: 40
                attunement: 40
                maxMana: 0
                maxStamina: 0
                maxAstra: 0
                currencyLoot:
                  Coin:
                    min: 8
                    max: 10
                protection:
                tier:
                band: 1
                xpScale:
                shop:
                """);
            Write("mobs/mob.fx.rat.yaml", """
                blueprintId: mob.fx.rat
                name: a training rat
                description: A training rat for fixture fights.
                keywords:
                - rat
                type: Creature
                level: 0
                maxHp: 200
                mind: 10
                body: 10
                spirit: 10
                attunement: 10
                maxMana: 0
                maxStamina: 0
                maxAstra: 0
                currencyLoot:
                  Coin:
                    min: 3
                    max: 6
                protection:
                tier:
                band: 1
                xpScale:
                shop:
                """);
            Write("rooms/room.fx.pit.yaml", """
                schemaVersion:
                id: room.fx.pit
                name: Pit
                description: The fixture pit. Something large waits here.
                areaId: area.fx
                x: 2
                y: 0
                z: 0
                exits:
                  West: room.fx.yard
                spawnRules:
                - id: mob.fx.brute
                  blueprintId: mob.fx.brute
                  count: 1
                  respawnDelaySeconds: 6
                """);
            Write("mobs/mob.fx.brute.yaml", """
                blueprintId: mob.fx.brute
                name: a training brute
                description: A training brute that wins fixture fights.
                keywords:
                - brute
                type: Creature
                level: 0
                maxHp: 2000
                mind: 10
                body: 200
                spirit: 10
                attunement: 10
                maxMana: 0
                maxStamina: 0
                maxAstra: 0
                currencyLoot:
                protection:
                tier:
                band: 3
                xpScale:
                shop:
                """);
            Write("mobs/mob.fx.keeper.yaml", """
                blueprintId: mob.fx.keeper
                name: the keeper
                description: The fixture shopkeeper.
                keywords:
                - keeper
                type: Vendor
                level: 0
                maxHp: 0
                mind: 0
                body: 0
                spirit: 0
                attunement: 0
                maxMana: 0
                maxStamina: 0
                maxAstra: 0
                currencyLoot:
                protection:
                - Untargetable
                - EffectImmune
                tier:
                band:
                xpScale:
                shop:
                  acceptedCurrency: Coin
                  tillSeed: 0
                  ratioOverride:
                  baseStock:
                  - blueprintId: item.fx.stick
                    quantity: 2
                """);
            Write("items/item.fx.stick.yaml", """
                blueprintId: item.fx.stick
                name: training stick
                description: A plain training stick.
                keywords:
                - stick
                itemType: Weapon
                wornSlots:
                - mainhand
                statBonuses:
                - targetScore: attackpower
                  magnitude: 1
                value: 10
                tier:
                band: 1
                """);
            Write("items/item.fx.pebble.yaml", """
                blueprintId: item.fx.pebble
                name: smooth pebble
                description: A smooth pebble, worth a coin to the keeper.
                keywords:
                - pebble
                itemType: Misc
                wornSlots:
                statBonuses:
                value: 2
                tier:
                band:
                """);
        }

        public string Directory { get; }

        /// <summary>A hash over every file's relative path and bytes, to prove a tree is unchanged.</summary>
        public static string HashTree(string root)
        {
            using var sha = SHA256.Create();
            foreach (var file in System.IO.Directory.GetFiles(root, "*", SearchOption.AllDirectories)
                         .OrderBy(f => f, StringComparer.Ordinal))
            {
                var rel = System.Text.Encoding.UTF8.GetBytes(Path.GetRelativePath(root, file));
                sha.TransformBlock(rel, 0, rel.Length, null, 0);
                var bytes = File.ReadAllBytes(file);
                sha.TransformBlock(bytes, 0, bytes.Length, null, 0);
            }
            sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
            return Convert.ToHexString(sha.Hash!);
        }

        public void Dispose()
        {
            try { System.IO.Directory.Delete(Directory, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private void Write(string relative, string yaml)
        {
            var path = Path.Combine(Directory, relative);
            System.IO.Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, yaml.Replace("\r\n", "\n") + "\n");
        }
    }
}
