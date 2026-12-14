using System.Linq;
using System.Threading.Tasks;
using Hedron.Core.ECS;
using Hedron.Core.Modules.Preferences;
using Hedron.Core.Modules.Preferences.Systems;
using Hedron.Core.Modules.Progression;
using Hedron.Core.Modules.Progression.Events;
using Hedron.Core.Modules.Progression.Handlers;
using Hedron.Core.Modules.Stats;
using Hedron.Tests.Harness;
using Xunit;

namespace Hedron.Tests.Progression
{
    /// <summary>
    /// Tier 2 — handler tests for <see cref="ProgressionNarrationHandler"/>.
    ///
    /// Asserts <b>that</b> a line was written and to whom. Prose is pinned only by the PT-1 T27
    /// characterization below (the typed message and its pre-conversion text).
    /// </summary>
    public sealed class ProgressionNarrationHandlerTests
    {
        private sealed class TestWorld
        {
            public EntityService Ecs { get; } = new();
            public IPreferenceSystem Preferences { get; }
            public RecordingBroadcastSystem Broadcast { get; } = new();
            public ProgressionNarrationHandler Handler { get; }
            public uint Player { get; }

            public TestWorld()
            {
                Preferences = new PreferenceSystem(Ecs);
                Handler = new ProgressionNarrationHandler(Preferences, Broadcast);
                Player = new EntityBuilder(Ecs).AsPlayer().Build();
            }
        }

        [Fact]
        public async Task An_award_writes_one_line_to_the_earner_when_enabled()
        {
            var world = new TestWorld();

            await world.Handler.HandleAsync(new ExperienceAwardedEvent(
                world.Player, ProgressionTrack.Of(ScoreId.Body), 12, XpSource.CombatKill));

            var sent = Assert.Single(world.Broadcast.ToEntity);
            Assert.Equal(world.Player, sent.EntityId);
            Assert.Empty(world.Broadcast.ToRoom);
            Assert.Empty(world.Broadcast.ToAll);
        }

        [Fact]
        public async Task An_ability_track_award_also_writes_one_line()
        {
            var world = new TestWorld();

            await world.Handler.HandleAsync(new ExperienceAwardedEvent(
                world.Player, ProgressionTrack.Ability("kick"), 4, XpSource.AbilityUse));

            Assert.Single(world.Broadcast.ToEntity);
        }

        [Fact]
        public async Task An_award_writes_nothing_when_the_xp_preference_is_off()
        {
            var world = new TestWorld();
            world.Preferences.Set(world.Player, PreferenceId.ProgressionXpMessages, enabled: false);

            await world.Handler.HandleAsync(new ExperienceAwardedEvent(
                world.Player, ProgressionTrack.Of(ScoreId.Body), 12, XpSource.CombatKill));

            Assert.Empty(world.Broadcast.ToEntity);
        }

        [Fact]
        public async Task An_improvement_writes_one_line_when_enabled()
        {
            var world = new TestWorld();

            await world.Handler.HandleAsync(new TrackImprovedEvent(
                world.Player, ProgressionTrack.Of(ScoreId.Body), 1));

            var sent = Assert.Single(world.Broadcast.ToEntity);
            Assert.Equal(world.Player, sent.EntityId);
        }

        [Fact]
        public async Task An_improvement_writes_nothing_when_the_improvement_preference_is_off()
        {
            var world = new TestWorld();
            world.Preferences.Set(world.Player, PreferenceId.ProgressionImprovementMessages, enabled: false);

            await world.Handler.HandleAsync(new TrackImprovedEvent(
                world.Player, ProgressionTrack.Ability("kick"), 2));

            Assert.Empty(world.Broadcast.ToEntity);
        }

        [Fact]
        public async Task The_two_preferences_gate_independently()
        {
            var world = new TestWorld();
            world.Preferences.Set(world.Player, PreferenceId.ProgressionXpMessages, enabled: false);

            await world.Handler.HandleAsync(new ExperienceAwardedEvent(
                world.Player, ProgressionTrack.Of(ScoreId.Body), 12, XpSource.CombatKill));
            await world.Handler.HandleAsync(new TrackImprovedEvent(
                world.Player, ProgressionTrack.Of(ScoreId.Body), 1));

            Assert.Single(world.Broadcast.ToEntity); // the improvement line only
        }

        [Fact]
        public async Task A_line_never_reaches_a_non_earner()
        {
            var world = new TestWorld();
            var bystander = new EntityBuilder(world.Ecs).AsPlayer().Build();

            await world.Handler.HandleAsync(new ExperienceAwardedEvent(
                world.Player, ProgressionTrack.Of(ScoreId.Body), 12, XpSource.CombatKill));

            Assert.DoesNotContain(world.Broadcast.ToEntity, sent => sent.EntityId == bystander);
        }

        // ── PT-1 T27: typed narration + text characterization ──────────────────
        // The one deliberate exception to "no prose": the expected strings are the pre-conversion
        // texts, pinning telnet parity end to end (T26 pins rendering).

        public static TheoryData<bool, string, int?, ProgressionNarrationMessage> TypedLines() => new()
        {
            { false, "score", null, new(ProgressionNarrationKind.XpAwarded, "Body", false, null, "You feel your Body grow stronger.") },
            { false, "ability", null, new(ProgressionNarrationKind.XpAwarded, "kick", true, null, "You feel more practiced with kick.") },
            { true, "score", 3, new(ProgressionNarrationKind.Improved, "Body", false, 3, "Your Body improves! (3)") },
            { true, "ability", 2, new(ProgressionNarrationKind.Improved, "kick", true, 2, "Your mastery of kick improves! (rank 2)") },
        };

        [Theory]
        [MemberData(nameof(TypedLines))]
        public async Task Each_line_is_a_typed_progression_narration_with_the_original_text(
            bool improvement, string track, int? count, ProgressionNarrationMessage expected)
        {
            var world = new TestWorld();
            var t = track == "ability" ? ProgressionTrack.Ability("kick") : ProgressionTrack.Of(ScoreId.Body);

            if (improvement)
                await world.Handler.HandleAsync(new TrackImprovedEvent(world.Player, t, count!.Value));
            else
                await world.Handler.HandleAsync(new ExperienceAwardedEvent(world.Player, t, 12, XpSource.CombatKill));

            Assert.Equal(expected, Assert.Single(world.Broadcast.ToEntity).Message);
        }
    }
}
