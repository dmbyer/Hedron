using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Hedron.Core.ECS;
using Hedron.Core.ECS.Components;
using Hedron.Core.Events;
using Hedron.Core.Modules.Account.Components;
using Hedron.Core.Modules.Time.Events;
using Hedron.Core.Systems;
using Hedron.Server;
using Hedron.Tests.Harness;
using Hedron.Tests.Playtest;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Hedron.Tests.GameServer
{
    /// <summary>
    /// The real telnet host with every hosted service: nothing overlaps on the game loop, shutdown
    /// keeps the last state, and two logins cannot both win one name or slot.
    /// </summary>
    public sealed class GameHostTests
    {
        private const string Password = "hunter22";
        private const string NamePrompt = "Enter a name for your character";

        // ── T1: concurrency ────────────────────────────────────────────────────

        [Fact]
        public async Task Commands_logins_ticks_and_flushes_never_overlap_and_keep_each_players_order()
        {
            using var content = new PlaytestFixtureContent();
            await using var game = await GameHost.StartAsync(
                content,
                // Zero keeps a flush queued behind whatever else is running.
                new Dictionary<string, string?> { ["Persistence:FlushIntervalSeconds"] = "0" },
                WithProbedPersistence);
            var names = new[] { "Alpha", "Bravo", "Delta", "Echo", "Golf", "Hotel", "India", "Kilo" };
            var walk = new[] { "east", "kill rat", "flee", "west", "get pebble", "drop pebble" };
            var lines = Enumerable.Repeat(walk, 4).SelectMany(l => l).Append("say finished").ToArray();
            var verbs = lines.Select(line => line.Split(' ')[0]).ToArray();

            var players = new List<(string Name, TelnetClient Client)>();
            foreach (var name in names)
                players.Add((name, await game.ConnectAsync()));

            // Everything is sent before anything is awaited, so logins and commands interleave.
            foreach (var (name, client) in players)
                client.Send(Registration(name).Concat(lines).ToArray());

            foreach (var (name, _) in players)
            {
                var id = await game.Probe.ConnectedAsync(name);
                await game.Probe.CommandsAsync(id, verbs.Length);
                Assert.Equal(verbs, game.Probe.CommandsOf(id));
            }

            await game.Probe.TicksAsync(1);
            await game.StopAsync();

            Assert.Equal(1, game.Probe.MostAtOnce);
            Assert.True(game.Get<ProbedPersistence>().Flushes > 0);
            Assert.Empty(game.Errors.Entries);
        }

        // ── T2: shutdown ───────────────────────────────────────────────────────

        [Fact]
        public async Task Stopping_with_players_connected_saves_them_for_the_next_host()
        {
            using var content = new PlaytestFixtureContent();
            var names = new[] { "Alpha", "Bravo", "Delta" };
            var ids = new List<uint>();

            await using (var game = await GameHost.StartAsync(content))
            {
                foreach (var name in names)
                {
                    var client = await game.ConnectAsync();
                    client.Send(Registration(name).Append("east").ToArray());
                    var id = await game.Probe.ConnectedAsync(name);
                    await game.Probe.CommandsAsync(id, 1);
                    ids.Add(id);
                }

                await game.StopAsync();

                Assert.Equal(ids.OrderBy(i => i), game.Probe.Disconnected.OrderBy(i => i));
                Assert.Empty(game.Errors.Entries);
            }

            await using var second = await GameHost.StartAsync(content);
            var saved = await OnLoopAsync(second, entities => entities.GetAllComponents<CharacterComponent>()
                .ToDictionary(
                    pair => pair.Component.CharacterName,
                    pair => entities.Get<LocationComponent>(pair.EntityId).RoomBlueprintId));

            Assert.Equal(names, saved.Keys.OrderBy(n => n, StringComparer.Ordinal));
            Assert.All(saved.Values, room => Assert.Equal(PlaytestFixtureContent.YardRoomId, room));
        }

        [Fact]
        public async Task A_tick_stuck_past_the_limit_delays_neither_the_timers_nor_the_final_flush()
        {
            using var content = new PlaytestFixtureContent();
            var time = new FakeTimeProvider();
            var stuck = new StuckTick();
            await using var game = await GameHost.StartAsync(
                content,
                new Dictionary<string, string?> { ["Persistence:FlushIntervalSeconds"] = "0" },
                services =>
                {
                    services.AddSingleton<TimeProvider>(time);
                    WithProbedPersistence(services);
                });
            game.Get<IEventBus>().Subscribe<HeartbeatTickEvent>(stuck);
            await stuck.Entered.WaitAsync(GameHost.Timeout);

            var stopping = game.BeginStop();
            // The only timer is the loop's stop limit, which is armed after the heartbeat, listener
            // and flush timer have already stopped around the stuck tick.
            await time.WhenTimersArmedAsync().WaitAsync(GameHost.Timeout);
            time.Advance(GameLoop.StopLimit);
            await stopping.WaitAsync(GameHost.Timeout);

            Assert.False(game.Get<ProbedPersistence>().FinalFlushCancelled);
            Assert.Contains(game.Errors.Entries, entry => entry.Contains("did not drain", StringComparison.Ordinal));
            stuck.Release();
        }

        // ── T6: login races ────────────────────────────────────────────────────

        [Fact]
        public async Task A_username_taken_during_the_password_step_is_refused_and_prompted_again()
        {
            using var content = new PlaytestFixtureContent();
            await using var game = await GameHost.StartAsync(content);
            var clients = new[] { await game.ConnectAsync(), await game.ConnectAsync() };
            var marks = new int[2];
            for (var i = 0; i < 2; i++)
            {
                clients[i].Send("no", "mira", Password);
                marks[i] = await clients[i].WaitForAsync("Confirm password:");
            }

            foreach (var client in clients)
                client.Send(Password);

            var (winner, loser) = await RaceAsync(clients, marks, "Account created", "already taken");
            var refused = await clients[loser].WaitForAsync("That username is already taken.", marks[loser]);
            await clients[loser].WaitForAsync("Username:", refused);
            await clients[winner].WaitForAsync(NamePrompt, marks[winner]);

            Assert.Equal(1, await OnLoopAsync(game, e => e.GetAllComponents<AccountComponent>().Count()));
        }

        [Fact]
        public async Task A_character_name_taken_at_the_same_moment_is_refused_and_prompted_again()
        {
            using var content = new PlaytestFixtureContent();
            await using var game = await GameHost.StartAsync(content);
            var clients = new[] { await game.ConnectAsync(), await game.ConnectAsync() };
            var marks = new int[2];
            for (var i = 0; i < 2; i++)
            {
                clients[i].Send("no", $"user{i}", Password, Password);
                marks[i] = await clients[i].WaitForAsync(NamePrompt);
            }

            foreach (var client in clients)
                client.Send("Mira");

            var (_, loser) = await RaceAsync(clients, marks, "Start Room", "already taken");
            var refused = await clients[loser].WaitForAsync("That character name is already taken.", marks[loser]);
            await clients[loser].WaitForAsync(NamePrompt, refused);

            Assert.Equal(1, await OnLoopAsync(game, e => e.GetAllComponents<CharacterComponent>().Count()));
        }

        [Fact]
        public async Task The_last_character_slot_goes_to_one_login_and_the_other_sees_the_new_roster()
        {
            using var content = new PlaytestFixtureContent();
            await using var game = await GameHost.StartAsync(
                content, new Dictionary<string, string?> { ["Account:MaxCharactersPerAccount"] = "2" });
            var first = await game.ConnectAsync();
            first.Send(Registration("First").ToArray());
            await game.Probe.ConnectedAsync("First");

            var clients = new[] { await game.ConnectAsync(), await game.ConnectAsync() };
            var marks = new int[2];
            var names = new[] { "Second", "Third" };
            for (var i = 0; i < 2; i++)
            {
                clients[i].Send("yes", "userFirst", Password, "new");
                marks[i] = await clients[i].WaitForAsync(NamePrompt);
            }

            for (var i = 0; i < 2; i++)
                clients[i].Send(names[i]);

            var (winner, loser) = await RaceAsync(clients, marks, "Start Room", "maximum of 2");
            var limit = await clients[loser].WaitForAsync("You have reached the maximum of 2 characters.", marks[loser]);
            var roster = await clients[loser].WaitForAsync("Your characters:", limit);
            await clients[loser].WaitForAsync($"2. {names[winner]}", roster);

            Assert.Equal(2, await OnLoopAsync(game, e => e.GetAllComponents<CharacterComponent>().Count()));
        }

        [Fact]
        public async Task A_password_being_hashed_does_not_hold_up_the_tick()
        {
            using var content = new PlaytestFixtureContent();
            var hasher = new BlockingHasher();
            await using var game = await GameHost.StartAsync(
                content, services: services => services.AddSingleton<IPasswordHasher>(hasher));
            var client = await game.ConnectAsync();
            client.Send("no", "slow", Password, Password);
            await hasher.Entered.WaitAsync(GameHost.Timeout);

            await game.Probe.TicksAsync(game.Probe.Ticks + 3);
            hasher.Release();

            await client.WaitForAsync(NamePrompt);
        }

        // ── Helpers ────────────────────────────────────────────────────────────

        private static IEnumerable<string> Registration(string characterName)
            => new[] { "no", $"user{characterName}", Password, Password, characterName };

        /// <summary>Which of two clients saw <paramref name="won"/> and which <paramref name="lost"/>.</summary>
        private static async Task<(int Winner, int Loser)> RaceAsync(
            TelnetClient[] clients, int[] marks, string won, string lost)
        {
            var first = await Task.WhenAny(
                clients[0].WaitForAsync(won, marks[0]), clients[0].WaitForAsync(lost, marks[0]));
            await first;
            var (winner, loser) = clients[0].Received.IndexOf(lost, marks[0], StringComparison.Ordinal) < 0
                ? (0, 1)
                : (1, 0);
            await clients[winner].WaitForAsync(won, marks[winner]);
            await clients[loser].WaitForAsync(lost, marks[loser]);
            return (winner, loser);
        }

        private static Task<T> OnLoopAsync<T>(GameHost game, Func<EntityService, T> read)
            => game.Get<IGameLoop>()
                .RunAsync("test read", () => Task.FromResult(read(game.Get<EntityService>())))
                .WaitAsync(GameHost.Timeout);

        private static void WithProbedPersistence(IServiceCollection services)
        {
            services.AddSingleton<PersistenceSystem>();
            services.AddSingleton(sp => new ProbedPersistence(
                sp.GetRequiredService<PersistenceSystem>(), sp.GetRequiredService<LoopProbe>()));
            services.AddSingleton<IPersistenceSystem>(sp => sp.GetRequiredService<ProbedPersistence>());
        }

        /// <summary>The real persistence, with its periodic flush counted as world work.</summary>
        private sealed class ProbedPersistence : IPersistenceSystem
        {
            private readonly IPersistenceSystem _inner;
            private readonly LoopProbe _probe;
            private int _flushes;

            public ProbedPersistence(IPersistenceSystem inner, LoopProbe probe)
            {
                _inner = inner;
                _probe = probe;
            }

            public int Flushes => Volatile.Read(ref _flushes);
            public bool? FinalFlushCancelled { get; private set; }

            public Task FlushDirtyAsync(CancellationToken ct = default) => _probe.ObserveAsync(async () =>
            {
                await _inner.FlushDirtyAsync(ct);
                Interlocked.Increment(ref _flushes);
            });

            public Task FlushAllAsync(CancellationToken ct = default)
            {
                FinalFlushCancelled = ct.IsCancellationRequested;
                return _inner.FlushAllAsync(ct);
            }

            public Task SaveEntityAsync(uint entityId, CancellationToken ct = default)
                => _inner.SaveEntityAsync(entityId, ct);

            public Task<IReadOnlyList<uint>> LoadAllAsync(CancellationToken ct = default)
                => _inner.LoadAllAsync(ct);
        }

        private sealed class StuckTick : IEventHandler<HeartbeatTickEvent>
        {
            private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
            private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

            public int Priority => int.MaxValue;
            public Task Entered => _entered.Task;
            public void Release() => _released.TrySetResult();

            public Task HandleAsync(HeartbeatTickEvent e)
            {
                _entered.TrySetResult();
                return _released.Task;
            }
        }

        private sealed class BlockingHasher : IPasswordHasher
        {
            private readonly PasswordHasher _inner = new();
            private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
            private readonly ManualResetEventSlim _released = new();

            public Task Entered => _entered.Task;
            public void Release() => _released.Set();

            public string Hash(string password)
            {
                _entered.TrySetResult();
                if (!_released.Wait(GameHost.Timeout))
                    throw new TimeoutException("The test never released the hasher.");
                return _inner.Hash(password);
            }

            public bool Verify(string password, string hash) => _inner.Verify(password, hash);
        }
    }
}
