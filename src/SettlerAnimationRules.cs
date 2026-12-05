namespace ValheimNpcCompanions
{
    public static class SettlerAnimationRules
    {
        public static bool Supported(string type) { return type == "Trigger" || type == "Bool"; }
    }
}
