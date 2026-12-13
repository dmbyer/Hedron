namespace Hedron.Core.Modules.Account
{
    public sealed class CharacterDefaultsOptions
    {
        public int AttributeDefault { get; set; } = 200;
        public int MaxHp { get; set; } = 2000;
        public int MaxMana { get; set; } = 1000;
        public int MaxStamina { get; set; } = 1000;
        public int MaxAstra { get; set; } = 200;
        public string[] StartingAbilities { get; set; } = ["kick", "empower"];
    }
}
