using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Hedron.Core.Commands;
using Hedron.Core.Commands.Authorization;
using Hedron.Core.Commands.Events;
using Hedron.Core.ECS.Components;
using Hedron.Core.Modules.Abilities.Commands;
using Hedron.Core.Modules.EntityState.Systems;
using Hedron.Core.Modules.Playtest;
using Hedron.Core.Output;
using Hedron.Core.Sessions;
using Hedron.Tests.Harness;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Hedron.Tests.Commands
{
    /// <summary>
    /// U6 (PT-2) — the dispatcher's outcome per dispatch. New behavior: a command refusing through
    /// <see cref="CommandContext.RefuseAsync"/> publishes <see cref="CommandOutcome.Rejected"/>.
    /// On-touch ratchet: the existing outcomes (ParseFailed, Unauthorized, Refused, Success, Threw).
    /// </summary>
    public sealed class CommandDispatcherTests
    {
        private const uint Invoker = 42;

        [Fact]
        public async Task RefuseAsync_writes_the_message_unchanged_and_publishes_Rejected()
        {
            var refusal = new CommandRefusalMessage("probe", RefusalKind.TargetNotFound, "You don't see that here.", OutputSeverity.System);
            var rig = new Rig(new TestCommand("probe", ctx => ctx.RefuseAsync(refusal)));

            await rig.DispatchAsync("probe");

            Assert.Same(refusal, Assert.Single(rig.Output.All).Message);
            Assert.Equal(CommandOutcome.Rejected, rig.SingleOutcome("probe"));
        }

        [Fact]
        public async Task A_command_that_does_not_refuse_publishes_Success()
        {
            var rig = new Rig(new TestCommand("probe", _ => Task.CompletedTask));

            await rig.DispatchAsync("probe");

            Assert.Equal(CommandOutcome.Success, rig.SingleOutcome("probe"));
        }

        [Fact]
        public async Task A_throw_after_RefuseAsync_publishes_Threw()
        {
            var rig = new Rig(new TestCommand("probe", async ctx =>
            {
                await ctx.RefuseAsync(new CommandRefusalMessage("probe", RefusalKind.Declined, "No.", OutputSeverity.System));
                throw new InvalidOperationException("boom");
            }));

            await rig.DispatchAsync("probe");

            Assert.Equal(CommandOutcome.Threw, rig.SingleOutcome("probe"));
        }

        [Fact]
        public async Task Consecutive_dispatches_do_not_share_a_sink()
        {
            var refuse = true;
            var rig = new Rig(new TestCommand("probe", ctx => refuse
                ? ctx.RefuseAsync(new CommandRefusalMessage("probe", RefusalKind.Declined, "No.", OutputSeverity.System))
                : Task.CompletedTask));

            await rig.DispatchAsync("probe");
            refuse = false;
            await rig.DispatchAsync("probe");

            Assert.Equal(new[] { CommandOutcome.Rejected, CommandOutcome.Success }, rig.Outcomes("probe"));
        }

        [Fact]
        public async Task An_unknown_verb_publishes_ParseFailed()
        {
            var rig = new Rig(new TestCommand("probe", _ => Task.CompletedTask));

            await rig.DispatchAsync("zzzunknown");

            Assert.Equal(CommandOutcome.ParseFailed, Assert.Single(rig.Executed).Outcome);
        }

        [Fact]
        public async Task A_known_verb_with_unparseable_arguments_publishes_ParseFailed_and_never_runs()
        {
            var ran = false;
            var schema = new CommandArgumentSchema(new[]
            {
                new CommandArgument("target", typeof(string), CommandArgumentKind.Token, Required: true, HelpText: null),
            });
            var rig = new Rig(new TestCommand("probe", _ => { ran = true; return Task.CompletedTask; }, schema: schema));

            await rig.DispatchAsync("probe");

            Assert.False(ran);
            Assert.Equal(CommandOutcome.ParseFailed, rig.SingleOutcome("probe"));
        }

        [Fact]
        public async Task An_admin_gated_verb_from_a_non_admin_publishes_Unauthorized_and_never_runs()
        {
            var ran = false;
            var rig = new Rig(new TestCommand("probe", _ => { ran = true; return Task.CompletedTask; },
                privileges: new IAuthorizationRequirement[] { new AdminRequirement() }));

            await rig.DispatchAsync("probe");

            Assert.False(ran);
            Assert.Equal(CommandOutcome.Unauthorized, rig.SingleOutcome("probe"));
        }

        [Fact]
        public async Task An_incapacitated_invoker_publishes_Refused_and_the_command_never_runs()
        {
            var ran = false;
            var rig = new Rig(new TestCommand("probe", _ => { ran = true; return Task.CompletedTask; }));
            rig.States.Incapacitated = true;

            await rig.DispatchAsync("probe");

            Assert.False(ran);
            Assert.Equal(CommandOutcome.Refused, rig.SingleOutcome("probe"));
        }

        [Fact]
        public async Task RefuseAsync_on_a_context_without_a_sink_still_writes()
        {
            var output = new RecordingOutput();
            var session = new BotSession(1, "Tester", () => 0);
            session.Bind(Invoker);
            var context = new CommandContext(session, Invoker, ParsedArguments.Empty, output.Create(session), new ServiceCollection().BuildServiceProvider());
            var refusal = new CommandRefusalMessage("probe", RefusalKind.MissingArgument, "Probe what?", OutputSeverity.System);

            await context.RefuseAsync(refusal);

            Assert.Same(refusal, Assert.Single(output.All).Message);
        }

        private sealed class Rig
        {
            private readonly CommandDispatcher _dispatcher;
            private readonly BotSession _session;

            public Rig(params ICommand[] commands)
            {
                var (_, provider) = TestComposition.Build(subscribe: false);
                _session = new BotSession(1, "Tester", () => 0);
                _session.Bind(Invoker);
                _dispatcher = new CommandDispatcher(
                    commands,
                    new DenyAll(),
                    provider.GetRequiredService<ICommandArgumentParser>(),
                    Output,
                    Bus,
                    States,
                    NullLogger<CommandDispatcher>.Instance,
                    provider,
                    new NoAbilityVerbs(),
                    provider.GetRequiredService<SkillInvocationCommand>());
            }

            public RecordingEventBus Bus { get; } = new();

            public RecordingOutput Output { get; } = new();

            public FakeStates States { get; } = new();

            public IEnumerable<CommandExecutedEvent> Executed => Bus.Published.OfType<CommandExecutedEvent>();

            public Task DispatchAsync(string line) => _dispatcher.DispatchAsync(_session, line);

            public IReadOnlyList<CommandOutcome> Outcomes(string verb) =>
                Executed.Where(e => e.Verb == verb).Select(e => e.Outcome).ToList();

            public CommandOutcome SingleOutcome(string verb) => Assert.Single(Outcomes(verb));
        }

        private sealed class TestCommand : ICommand
        {
            private readonly Func<CommandContext, Task> _execute;

            public TestCommand(
                string name,
                Func<CommandContext, Task> execute,
                CommandArgumentSchema? schema = null,
                IReadOnlyList<IAuthorizationRequirement>? privileges = null)
            {
                Name = name;
                _execute = execute;
                ArgumentSchema = schema ?? CommandArgumentSchema.Empty;
                RequiredPrivileges = privileges ?? Array.Empty<IAuthorizationRequirement>();
            }

            public string Name { get; }
            public IReadOnlyList<string> Aliases => Array.Empty<string>();
            public CommandCategory Category => CommandCategory.Player;
            public string ShortDescription => "test";
            public string LongDescription => "test";
            public string Usage => Name;
            public IReadOnlyList<IAuthorizationRequirement> RequiredPrivileges { get; }
            public CommandArgumentSchema ArgumentSchema { get; }
            public CommandMatchingMode MatchingMode => CommandMatchingMode.Full;
            public Task ExecuteAsync(CommandContext context) => _execute(context);
        }

        private sealed class DenyAll : IAuthorizationChecker
        {
            public bool IsSatisfied(IAuthorizationRequirement requirement, ISession session) => false;
        }

        private sealed class NoAbilityVerbs : IAbilityVerbResolver
        {
            public bool TryResolve(uint actorEntityId, string verbToken, out string abilityId)
            {
                abilityId = string.Empty;
                return false;
            }

            public IReadOnlyList<string> GetInvocableVerbs(uint actorEntityId) => Array.Empty<string>();
        }

        public sealed class FakeStates : IEntityStateService
        {
            public bool Incapacitated { get; set; }
            public bool TryEnterState(uint entityId, EntityStateFlags state, out string? failReason) { failReason = null; return true; }
            public bool CanEnterState(uint entityId, EntityStateFlags state, out string? failReason) { failReason = null; return true; }
            public void ExitState(uint entityId, EntityStateFlags state) { }
            public bool IsInState(uint entityId, EntityStateFlags state) => Incapacitated && state.HasFlag(EntityStateFlags.Incapacitated);
            public EntityStateFlags GetStates(uint entityId) => Incapacitated ? EntityStateFlags.Incapacitated : default;
        }
    }
}
