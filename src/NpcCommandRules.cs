namespace ValheimNpcCompanions
{
    public static class NpcCommandRules
    {
        // Recruitment attribution is bookkeeping, never authority over a base NPC.
        public static bool CanOrder(long playerId, bool nearby)
        { return playerId != 0 && nearby; }
    }
}
