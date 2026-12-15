namespace Hedron.Core.Modules.Account
{
    public sealed class CharacterDefaultsOptions
    {
        public int AttributeDefault { get; set; } = 200;
        public int MaxHp { get; set; } = 2000;
        public int MaxMana { get; set; } = 1000;
        public int MaxStamina { get; set; } = 1000;
        public int MaxAstra { get; set; } = 200;
        // Empty on purpose: the binder appends a configured array onto a non-empty initializer, so a
        // compiled default here would duplicate the list. appsettings.json owns it.
        public string[] StartingAbilities { get; set; } = [];
    }
}
