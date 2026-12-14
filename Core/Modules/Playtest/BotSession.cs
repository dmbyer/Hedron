using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Hedron.Core.Output;
using Hedron.Core.Sessions;

namespace Hedron.Core.Modules.Playtest
{
    /// <summary>
    /// The <c>playtest</c> transport: an <see cref="ISession"/> whose output is the agent
    /// formatter's JSON, kept as stamped <see cref="Observation"/>s, and whose input is a FIFO of
    /// command lines the tick driver dispatches. Confined to its world: the inbox is written only
    /// inside the world's own flow (a dispatch flush or the tick flush).
    /// </summary>
    public sealed class BotSession : ISession
    {
        private readonly Func<long> _currentTick;
        private readonly Queue<string> _pending = new();
        private readonly List<Observation> _inbox = new();
        private int _seq;

        /// <param name="index">The session index: 0 = the setup actor, 1…N = bots in creation order.</param>
        /// <param name="name">The character name this session plays.</param>
        /// <param name="currentTick">The tick to stamp each delivered line with.</param>
        public BotSession(int index, string name, Func<long> currentTick)
        {
            if (index < 0) throw new ArgumentOutOfRangeException(nameof(index));
            Index = index;
            Name = name;
            _currentTick = currentTick;
            SessionId = DeterministicId(index);
        }

        /// <summary>A session id derived from the index alone, so buffer flush order never depends on random GUIDs.</summary>
        public static Guid DeterministicId(int index) =>
            new(index, 0x7074, 0x0001, new byte[] { 0, 0, 0, 0, 0, 0, 0, 0 });

        public int Index { get; }

        public string Name { get; }

        public Guid SessionId { get; }

        public uint PlayerEntityId { get; private set; }

        public string TransportKey => AgentOutputFormatter.TransportKeyValue;

        public bool SupportsColor => false;

        /// <summary>Lines waiting for the tick driver.</summary>
        public int PendingInputCount => _pending.Count;

        /// <summary>Binds the session to its character (the transport's own state, as on telnet).</summary>
        public void Bind(uint playerEntityId) => PlayerEntityId = playerEntityId;

        /// <summary>Clears the binding after the character leaves the world.</summary>
        public void Unbind() => PlayerEntityId = 0;

        /// <summary>
        /// Receives one rendered line. Blank lines (the separator the buffer writes before the
        /// prompt) carry no message and are dropped; every other line is stamped (tick, seq).
        /// </summary>
        public Task SendLineAsync(string text)
        {
            if (!string.IsNullOrWhiteSpace(text))
                _inbox.Add(new Observation(_currentTick(), ++_seq, text));
            return Task.CompletedTask;
        }

        public void EnqueueInput(string line) => _pending.Enqueue(line);

        public bool TryDequeueInput(out string line) => _pending.TryDequeue(out line!);

        /// <summary>Returns and clears every observation delivered so far.</summary>
        public IReadOnlyList<Observation> DrainObservations()
        {
            var drained = _inbox.ToArray();
            _inbox.Clear();
            return drained;
        }
    }
}
