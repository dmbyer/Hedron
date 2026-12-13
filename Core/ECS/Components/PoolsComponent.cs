namespace Hedron.Core.ECS.Components
{
    [Persistent]
    public sealed class PoolsComponent : IComponent
    {
        public int MaxHp { get; set; } = 2000;
        public int CurrentHp { get; set; } = 2000;
        public int MaxMana { get; set; } = 1000;
        public int CurrentMana { get; set; } = 1000;
        public int MaxStamina { get; set; } = 1000;
        public int CurrentStamina { get; set; } = 1000;
        public int MaxAstra { get; set; } = 200;
        public int CurrentAstra { get; set; } = 200;
    }
}
