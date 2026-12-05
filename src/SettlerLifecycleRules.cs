namespace ValheimNpcCompanions
{
    public static class SettlerLifecycleRules
    {
        public static bool RestoreFollow(bool sorting, bool guarding, bool acting, bool busy, bool deferredFollow)
        { return !sorting && !guarding && !acting && !busy && !deferredFollow; }
        public static bool ResetWork(bool wasOwner, bool owner, int observedGeneration, int generation)
        { return wasOwner != owner || observedGeneration != generation; }
    }
}
