using System;

namespace ValheimNpcCompanions
{
    public static class SettlerDoorRules
    {
        public static bool MayOpen(bool placed, bool locked, bool oneWay, bool access, int state, uint revision, uint expected)
        { return placed && !locked && !oneWay && access && state == 0 && revision == expected; }
        public static bool MayClose(bool tracked, bool clear, double age, bool crossed, float distance, bool openerPresent)
        {
            if (!tracked || !clear || double.IsNaN(age) || double.IsInfinity(age) || age < 2) return false;
            if (!openerPresent) return age >= 10;
            if (float.IsNaN(distance) || float.IsInfinity(distance) || distance < 0) return false;
            return crossed && distance >= 1.5f || age >= 10 && distance >= 3.5f;
        }
    }
}
