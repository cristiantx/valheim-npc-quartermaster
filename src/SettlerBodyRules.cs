namespace ValheimNpcCompanions
{
    public static class SettlerBodyRules
    {
        public static HitData.DamageModifiers HumanDamage(HitData.DamageModifiers player)
        {
            // Player's non-player filter is applied by Player combat code. A plain
            // Humanoid must receive ordinary enemy damage, rather than inherit it.
            player.m_nonPlayer = HitData.DamageModifier.Normal;
            return player;
        }
    }
}
