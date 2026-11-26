namespace Devlander.RelicEngine.Tests
{
    // Damage kinds a test game defines for itself, as a real game does.
    public static class TestDamage
    {
        public static readonly DamageKind Sword = new DamageKind(0, "Sword");
        public static readonly DamageKind Blast = new DamageKind(1, "Blast");
    }
}
