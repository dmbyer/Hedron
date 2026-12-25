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
    /// with its text to its audience. Round lines (miss and hit) reach the attacker as Self, a
    /// player defender as Target, and everyone else in the third person as Others, so no
    /// bystander reads "…misses you" (playtest step 5c, the combat-audience fix).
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
        public async Task A_player_miss_narrates_to_the_attacker_and_in_third_person_to_bystanders()
        {
            await _handler.HandleAsync(Round(_player, _mob, hit: false, damage: 0));

            Assert.Equal(2, _broadcast.RoomAudiences.Count);
            Sent(0, new(Missed, Self, "Bota", "a training rat", null, "You miss a training rat."), (true, false, false));
            Sent(1, new(Missed, Others, "Bota", "a training rat", null, "Bota misses a training rat."), (false, false, true));
        }

        [Fact]
        public async Task A_mob_miss_narrates_to_the_target_and_in_third_person_to_bystanders()
        {
            await _handler.HandleAsync(Round(_mob, _player, hit: false, damage: 0));

            Assert.Equal(2, _broadcast.RoomAudiences.Count);
            Sent(0, new(Missed, Target, "a training rat", "Bota", null, "a training rat misses you."), (true, false, false));
            Sent(1, new(Missed, Others, "a training rat", "Bota", null, "a training rat misses Bota."), (false, false, true));
        }

        [Fact]
        public async Task A_player_hit_narrates_to_the_attacker_and_to_bystanders()
        {
            await _handler.HandleAsync(Round(_player, _mob, hit: true, damage: 7));

            Assert.Equal(2, _broadcast.RoomAudiences.Count);
            Sent(0, new(Hit, Self, "Bota", "a training rat", 7, "You hit a training rat for 7 damage."), (true, false, false));
            Sent(1, new(Hit, Others, "Bota", "a training rat", 7, "Bota hits a training rat for 7 damage."), (false, false, true));
        }

        [Fact]
        public async Task A_mob_hit_narrates_to_the_target_and_in_third_person_to_bystanders()
        {
            await _handler.HandleAsync(Round(_mob, _player, hit: true, damage: 4));

            Assert.Equal(2, _broadcast.RoomAudiences.Count);
            Sent(0, new(Hit, Target, "a training rat", "Bota", 4, "a training rat hits you for 4 damage."), (true, false, false));
            Sent(1, new(Hit, Others, "a training rat", "Bota", 4, "a training rat hits Bota for 4 damage."), (false, false, true));
        }

        [Fact]
        public async Task No_bystander_ever_reads_a_second_person_round_line()
        {
            await _handler.HandleAsync(Round(_player, _mob, hit: false, damage: 0));
            await _handler.HandleAsync(Round(_mob, _player, hit: false, damage: 0));
            await _handler.HandleAsync(Round(_player, _mob, hit: true, damage: 7));
            await _handler.HandleAsync(Round(_mob, _player, hit: true, damage: 4));

            foreach (var (_, message, audience) in _broadcast.RoomAudiences)
            {
                if (audience?.Invoke(Bystander) ?? true)
                {
                    var line = Assert.IsType<CombatNarrationMessage>(message);
                    Assert.Equal(Others, line.Perspective);
                    Assert.DoesNotMatch(@"(?i)\byou\b", line.Text);
                }
            }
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
                attacker, defender, damage, hit, hit ? CombatRoundOutcome.Hit : CombatRoundOutcome.Miss, DefenderHpBefore: 100, DefenderHpAfter: 100));
    }
}
