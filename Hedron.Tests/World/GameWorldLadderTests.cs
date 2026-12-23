using System.Collections.Generic;
using System.IO;
using System.Linq;
using Hedron.Core.ECS;
using Hedron.Core.Modules.Abilities;
using Hedron.Core.Modules.Effects;
using Hedron.Core.Modules.Account;
using Hedron.Core.Modules.Attributes.Systems;
using Hedron.Core.Modules.BalanceInspection.Standards;
using Hedron.Core.Modules.BalanceInspection.Systems;
using Hedron.Core.Modules.Death;
using Hedron.Core.Modules.Effects.Systems;
using Hedron.Core.Modules.Items.Templates;
using Hedron.Core.Modules.Mobs.Systems;
using Hedron.Core.Modules.Mobs.Templates;
using Hedron.Core.Modules.Progression;
using Hedron.Core.Modules.Progression.Systems;
using Hedron.Core.Modules.Simulation;
using Hedron.Core.Modules.Simulation.Systems;
using Hedron.Core.Modules.Stats.Systems;
using Hedron.Core.Systems;
using Hedron.Tests.Harness;
using Hedron.Tests.Simulation;
using Microsoft.Extensions.Options;
using Xunit;

namespace Hedron.Tests.World
{
    /// <summary>
    /// Game-world tier — the hunting ladder over the committed <c>content/world/</c>
    /// (balance-calibration WP4, R16 and R20), under the shipped compiled defaults:
    /// <list type="bullet">
    ///   <item>every committed reference-vs-mob scenario's <c>huntingLadder</c> verdict passes at
    ///   its committed seed and N (grading, not a sweep — R12);</item>
    ///   <item>a fresh character reads every committed B1 hunting mob as <i>easy</i> (the in-cell
    ///   rung), and a synthetic mob-scale (0,3) target as <i>dangerous</i> or worse.</item>
    /// </list>
    /// A retune or an adoption that pushes a B1 mob off its rung fails here, not in a playtest.
    /// </summary>
    public sealed class GameWorldLadderTests : IClassFixture<GameWorldContentFixture>
    {
        private readonly GameWorldContentFixture _world;

        public GameWorldLadderTests(GameWorldContentFixture world)
        {
            _world = world;
        }

        public static IEnumerable<object[]> CommittedHunts()
        {
            var directory = Path.Combine(TestComposition.GameWorldDirectory(), "sim");
            return Directory.GetFiles(directory, "*.yaml")
                .Select(Path.GetFileName)
                .Where(name => name!.Contains("combat"))
                .OrderBy(name => name, System.StringComparer.Ordinal)
                .Select(name => new object[] { name! });
        }

        [Theory]
        [MemberData(nameof(CommittedHunts))]
        public void Every_committed_hunt_passes_its_ladder_rung(string scenarioFile)
        {
            var scenario = Store().Load(Path.Combine(_world.ScenarioDirectory, scenarioFile));
            var runner = SimulationTestFixtures.NewRunner(new FakeClock(), _world.Standards, Catalog());

            var report = runner.Run(scenario);

            var graded = report.Verdicts.Where(v => v.Grade is not null).ToList();
            Assert.NotEmpty(graded); // a reference-vs-mob scenario is always ladder-graded
            Assert.All(graded, v => Assert.True(v.Passed == true, $"{scenarioFile}: {v.Reason}"));
        }

        [Fact]
        public void A_fresh_character_reads_every_B1_hunting_mob_as_easy()
        {
            var (relative, player) = FreshCharacter();
            var readout = new MobPowerReadoutSystem(Oracle(), new MobPowerProjectionSystem(), new BalanceStandardsRegistry(_world.Standards));
            var b1 = _world.Registry.AllBlueprintIds()
                .Where(id => id.StartsWith("mob.east_fields.", System.StringComparison.Ordinal))
                .Select(id => _world.Registry.TryGet(id, out var t) ? t : null)
                .OfType<MobTemplate>()
                .ToList();

            Assert.True(b1.Count >= 3, "the Field must hold at least three hunting mobs");
            Assert.All(b1, mob =>
            {
                var reading = relative.Relate(player, readout.Read(mob).Power, PowerScale.Mob);
                Assert.True(reading.Label == RelativePowerLabel.Easy,
                    $"{mob.BlueprintId} read {reading.Label} (rung {reading.RungDistance:0.00})");
            });
        }

        [Fact]
        public void A_fresh_character_reads_a_mob_scale_band_3_target_as_dangerous_or_worse()
        {
            var (relative, player) = FreshCharacter();
            var range = Oracle().TargetRange(0, 3, PowerScale.Mob);

            var reading = relative.Relate(player, (range.MinPower + range.MaxPower) / 2, PowerScale.Mob);

            Assert.True(reading.Label >= RelativePowerLabel.Dangerous, $"(0,3) midpoint read {reading.Label} (rung {reading.RungDistance:0.00})");
        }

        private IPowerBudgetSystem Oracle() => new PowerBudgetSystem(_world.Standards.Tunables);

        /// <summary>
        /// A fresh character as shipped — built from <see cref="CharacterDefaultsOptions"/> and
        /// <see cref="DeathOptions"/>, not the old-scale <see cref="EntityBuilder"/> mechanism
        /// defaults (gap slice 5e) — on a real stat stack over the game world oracle.
        /// </summary>
        private (IRelativePowerSystem Relative, uint Player) FreshCharacter()
        {
            var ecs = new EntityService();
            var effects = new EffectSystem(ecs, System.Array.Empty<IEffectContributor>());
            var attributes = new AttributeSystem(ecs, effects, Options.Create(new DeathOptions()));
            var relative = new RelativePowerSystem(ecs, new StatSystem(attributes, effects), Oracle());
            var d = new CharacterDefaultsOptions();
            var player = new EntityBuilder(ecs).AsPlayer()
                .WithAttributes(mind: d.AttributeDefault, body: d.AttributeDefault, spirit: d.AttributeDefault, attunement: d.AttributeDefault)
                .WithPools(hp: d.MaxHp, mana: d.MaxMana, stamina: d.MaxStamina, astra: d.MaxAstra)
                .Build();
            return (relative, player);
        }

        private SimScenarioStore Store() => new(
            new ISimCombatantPolicy[] { new MeleeOnlyPolicy(), new RoundRobinPolicy(), new CooldownFirstPolicy(new AbilityRegistry(), new EffectRegistry()) },
            Options.Create(new SimulationOptions { ScenarioDirectory = _world.ScenarioDirectory }));

        private SimulationTestFixtures.InMemoryContentCatalog Catalog()
        {
            var catalog = new SimulationTestFixtures.InMemoryContentCatalog();
            foreach (var id in _world.Registry.AllBlueprintIds())
            {
                if (!_world.Registry.TryGet(id, out var template))
                    continue;
                if (template is MobTemplate mob)
                    catalog.Add(mob);
                else if (template is ItemTemplate item)
                    catalog.Add(item);
            }
            return catalog;
        }
    }
}
