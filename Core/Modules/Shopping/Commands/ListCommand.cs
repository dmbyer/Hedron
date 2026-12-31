using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Hedron.Core.Commands;
using Hedron.Core.Commands.Authorization;
using Hedron.Core.ECS;
using Hedron.Core.ECS.Components;
using Hedron.Core.Modules.Economy;
using Hedron.Core.Modules.Shopping.Systems;
using Hedron.Core.Output;

using Hedron.Core.Modules.Shopping.Components;
using Hedron.Core.Systems.Selection;

namespace Hedron.Core.Modules.Shopping.Commands
{
    /// <summary>
    /// Player verb <c>list</c>. Browses the shop's inventory — base stock and buy-back shelf
    /// together — showing each item's name and buy price. No state mutation.
    ///
    /// <para>
    /// Thin (INV-8): resolves the shopkeeper — a named one through the room's mob view
    /// (<see cref="IRoomContentsSystem.TryFindMob"/>, refused if it keeps no shop), otherwise the
    /// room's first shopkeeper (<see cref="IShopSystem.TryFindShopkeeper"/>) — calls
    /// <see cref="IShopSystem.GetListing(uint, uint)"/> (identical rows stacked with a leading
    /// <c>(xN)</c>), and renders the listing to the invoker. Acquired rows are flagged as
    /// "(buy-back)" in the output.
    /// </para>
    /// </summary>
    public sealed class ListCommand : ICommand
    {
        private readonly IShopSystem _shopSystem;
        private readonly EntityService _entityService;
        private readonly ICurrencyRegistry _currencyRegistry;
        private readonly IRoomContentsSystem _roomContents;

        public string Name => "list";
        public IReadOnlyList<string> Aliases { get; } = Array.Empty<string>();
        public CommandCategory Category => CommandCategory.Player;
        public CommandMatchingMode MatchingMode => CommandMatchingMode.Partial;
        public string ShortDescription => "Browse a shop's wares.";
        public string LongDescription =>
            "Lists all items for sale at a shopkeeper in the room, including the buy-back shelf.";
        public string Usage => "list [shopkeeper]";
        public IReadOnlyList<IAuthorizationRequirement> RequiredPrivileges { get; } =
            Array.Empty<IAuthorizationRequirement>();

        public CommandArgumentSchema ArgumentSchema { get; }

        public ListCommand(
            IShopSystem shopSystem,
            EntityService entityService,
            ICurrencyRegistry currencyRegistry,
            IRoomContentsSystem roomContents)
        {
            _shopSystem = shopSystem;
            _entityService = entityService;
            _currencyRegistry = currencyRegistry;
            _roomContents = roomContents;

            ArgumentSchema = new CommandArgumentSchema(new[]
            {
                new CommandArgument("shopkeeper", typeof(TargetSpec), CommandArgumentKind.RestOfLine,
                    Required: false, "Name or keyword of the shopkeeper."),
            });
        }

        public async Task ExecuteAsync(CommandContext context)
        {
            if (!_entityService.TryGet<LocationComponent>(context.InvokerEntityId, out var location))
            {
                await context.RefuseAsync(
                    new CommandRefusalMessage(Name, RefusalKind.NoLocation, "You have no location.", OutputSeverity.Error))
                    .ConfigureAwait(false);
                return;
            }

            var shopEntityId = ResolveShopkeeper(context, location!.RoomEntityId);
            if (shopEntityId == 0)
            {
                await context.RefuseAsync(
                    new CommandRefusalMessage(Name, RefusalKind.NoShopkeeper, "There is no shopkeeper here.", OutputSeverity.System))
                    .ConfigureAwait(false);
                return;
            }

            var listing = _shopSystem.GetListing(context.InvokerEntityId, shopEntityId);

            if (listing.Rows.Count == 0)
            {
                await context.Output.WriteAsync(
                    new ShopListingMessage(Array.Empty<ShopListingLine>(), "The shop has nothing for sale."))
                    .ConfigureAwait(false);
                return;
            }

            var sb = new StringBuilder();
            var lines = new List<ShopListingLine>(listing.Rows.Count);
            sb.AppendLine("Items for sale:");
            foreach (var row in listing.Rows)
            {
                var price = CurrencyFormatter.FormatAmount(row.BuyPrice, row.Currency, _currencyRegistry);
                var flag = row.IsAcquired ? " (buy-back)" : string.Empty;
                sb.AppendLine($"  {ListingRow.StackPrefix(row.Count)}{row.Name} — {price}{flag}");
                lines.Add(new ShopListingLine(row.Name, row.BuyPrice, row.Currency, row.IsAcquired, row.Count));
            }

            await context.Output.WriteAsync(
                new ShopListingMessage(lines, sb.ToString().TrimEnd()))
                .ConfigureAwait(false);
        }

        // ── Private helpers ──────────────────────────────────────────────────────

        /// <summary>
        /// A named shopkeeper is the room mob the spec picks — refused (0) when that mob keeps no
        /// shop, never skipped to the next match. No argument, or a name that matches no mob, falls
        /// back to the room's first shopkeeper (<see cref="IShopSystem.TryFindShopkeeper"/>).
        /// Returns 0 if none found.
        /// </summary>
        private uint ResolveShopkeeper(CommandContext context, uint roomEntityId)
        {
            var observer = context.InvokerEntityId;
            if (context.Args.TryGet<TargetSpec>("shopkeeper", out var target)
                && _roomContents.TryFindMob(observer, roomEntityId, target, out var named))
            {
                return _entityService.HasComponent<ShopComponent>(named) ? named : 0u;
            }

            return _shopSystem.TryFindShopkeeper(observer, roomEntityId, out var shop) ? shop : 0u;
        }
    }
}
