using System.Threading.Tasks;
using Hedron.Core.ECS;
using Hedron.Core.ECS.Components;
using Hedron.Core.Modules.Combat;
using Hedron.Core.Modules.Combat.Events;
using Hedron.Core.Modules.Combat.Handlers;
using Hedron.Core.Output;
using Hedron.Tests.Harness;
using Xunit;
using static Hedron.Core.Modules.Combat.CombatNarrationKind;
using static Hedron.Core.Output.NarrationPerspective;

namespace Hedron.Tests.Combat
{
    /// <summary>
    /// PT-1 T27 — every <see cref="CombatHandler"/> site emits <see cref="CombatNarrationMessage"/>
    /// with the pre-conversion text to the pre-conversion audience. The miss line reaching the
    /// whole room, and the mob's "hits you" line reaching everyone but the mob, are pre-existing
    /// quirks pinned as-is (backlog: combat-audience fix before PT-3).
    /// </summary>
    public sealed class CombatHandlerTests
    {
        private const uint Room = 1, Bystander = 999;
        private readonly EntityService _ecs = new();
        private readonly RecordingBroadcastSystem _broadcast = new();
        private readonly CombatHandler _handler;
        private readonly uint _player, _mob;

        public CombatHandlerTests()
        {
            _handler = new CombatHandler(_ecs, _broadcast);
            _player = new EntityBuilder(_ecs).AsPlayer().With(new PlayerComponent { DisplayName = "Bota" }).InRoom(Room).Build();
            _mob = new EntityBuilder(_ecs).AsMob("a training rat").InRoom(Room).Build();
        }

        private void Sent(int i, CombatNarrationMessage expected, (bool, bool, bool) reach) =>
            NarrationAssert.Sent(_broadcast.RoomAudiences, i, expected, _player, _mob, Bystander, reach);

        [Fact]
        public async Task Engagement_narrates_to_the_attacker_and_to_the_room()
        {
            await _handler.HandleAsync(new CombatStartedEvent(_player, _mob, Room));

            Assert.Equal(2, _broadcast.RoomAudiences.Count);
            Sent(0, new(Engaged, Self, "Bota", "a training rat", null, "You attack a training rat!"), (true, false, false));
            Sent(1, new(Engaged, Others, "Bota", "a training rat", null, "Bota attacks a training rat!"), (false, true, true));
        }

        [Fact]
        public async Task A_player_miss_reaches_the_whole_room()
        {
            await _handler.HandleAsync(Round(_player, _mob, hit: false, damage: 0));

            Sent(0, new(Missed, NarrationPerspective.Room, "Bota", "a training rat", null, "You miss a training rat."), (true, true, true));
            Assert.Single(_broadcast.RoomAudiences);
        }

        [Fact]
        public async Task A_mob_miss_reaches_the_whole_room()
        {
            await _handler.HandleAsync(Round(_mob, _player, hit: false, damage: 0));

            Sent(0, new(Missed, NarrationPerspective.Room, "a training rat", "Bota", null, "a training rat misses you."), (true, true, true));
        }

        [Fact]
        public async Task A_player_hit_narrates_to_the_attacker_and_to_everyone_else()
        {
            await _handler.HandleAsync(Round(_player, _mob, hit: true, damage: 7));

            Assert.Equal(2, _broadcast.RoomAudiences.Count);
            Sent(0, new(Hit, Self, "Bota", "a training rat", 7, "You hit a training rat for 7 damage."), (true, false, false));
            Sent(1, new(Hit, Others, "Bota", "a training rat", 7, "Bota hits a training rat for 7 damage."), (false, true, true));
        }

        [Fact]
        public async Task A_mob_hit_reaches_everyone_but_the_mob()
        {
            await _handler.HandleAsync(Round(_mob, _player, hit: true, damage: 4));

            Assert.Single(_broadcast.RoomAudiences);
            // Audience is "not the attacker": here the actor slot is the mob.
            var (_, message, audience) = _broadcast.RoomAudiences[0];
            Assert.Equal(new CombatNarrationMessage(Hit, Others, "a training rat", "Bota", 4, "a training rat hits you for 4 damage."), message);
            Assert.Equal((false, true, true), NarrationAssert.Reach(audience, _mob, _player, Bystander));
        }

        [Theory]
        [InlineData("a training rat", "a training rat")]
        [InlineData(null, "the creature")]
        public async Task A_kill_narrates_slain_to_the_attacker_and_to_the_room(string? defenderName, string shown)
        {
            await _handler.HandleAsync(new CombatEndedEvent(_player, _mob, CombatEndOutcome.MobDied, Room, defenderName));

            Sent(0, new(Slain, Self, "Bota", shown, null, $"You have slain {shown}!"), (true, false, false));
            Sent(1, new(Slain, Others, "Bota", shown, null, $"Bota has slain {shown}!"), (false, true, true));
        }

        [Fact]
        public async Task A_flee_narrates_to_the_player_and_to_the_room()
        {
            await _handler.HandleAsync(new CombatEndedEvent(_player, _mob, CombatEndOutcome.PlayerFled, Room));

            Sent(0, new(Fled, Self, "Bota", null, null, "You flee from combat!"), (true, false, false));
            Sent(1, new(Fled, Others, "Bota", null, null, "Bota flees from combat!"), (false, true, true));
        }

        [Fact]
        public async Task Being_beaten_unconscious_narrates_to_the_defender_and_to_the_room()
        {
            await _handler.HandleAsync(new CombatEndedEvent(_mob, _player, CombatEndOutcome.PlayerIncapacitated, Room));

            Sent(0, new(Incapacitated, Self, "a training rat", "Bota", null, "You have been beaten unconscious!"), (true, false, false));
            Sent(1, new(Incapacitated, Others, "a training rat", "Bota", null, "Bota has been beaten unconscious!"), (false, true, true));
        }

        private static CombatRoundEvent Round(uint attacker, uint defender, bool hit, int damage) =>
            new(attacker, defender, Room, new CombatRoundResult(
                attacker, defender, damage, hit, hit ? CombatRoundOutcome.Hit : CombatRoundOutcome.Miss));
    }
}
