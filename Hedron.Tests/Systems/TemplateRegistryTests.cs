using Hedron.Core.ECS;
using Hedron.Core.Systems;
using Xunit;

namespace Hedron.Tests.Systems
{
    /// <summary>
    /// System-unit tier — <see cref="TemplateRegistry.AllBlueprintIds"/> ordering (PT-1 T5). Boot
    /// spawn order, and so entity ids, must not depend on per-process string-hash randomization.
    /// </summary>
    public sealed class TemplateRegistryTests
    {
        private sealed class StubTemplate : IEntityTemplate
        {
            public StubTemplate(string id) => BlueprintId = id;
            public string BlueprintId { get; }
            public void Apply(Entity entity, EntityService entityService) { }
        }

        [Fact]
        public void AllBlueprintIds_is_ordinal_ignore_case_sorted_whatever_the_registration_order()
        {
            var registry = new TemplateRegistry(new EntityService());
            foreach (var id in new[] { "room.b", "Mob.z", "item.a", "room.A", "area.x", "mob.c" })
                registry.Register(id, new StubTemplate(id));

            Assert.Equal(
                new[] { "area.x", "item.a", "mob.c", "Mob.z", "room.A", "room.b" },
                registry.AllBlueprintIds());
        }
    }
}
