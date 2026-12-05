namespace ValheimNpcCompanions
{
    public static class ChestReachRules
    {
        public const float InteractionRange = 3.5f;
        public const float EndpointRange = 3f; // Margin for native movement stopping short.
        public static bool InReach(float distance)
        { return !float.IsNaN(distance) && !float.IsInfinity(distance) && distance >= 0 && distance <= InteractionRange; }
        public static bool ValidEndpoint(float distance)
        { return !float.IsNaN(distance) && !float.IsInfinity(distance) && distance >= 0 && distance <= EndpointRange; }
    }
}
