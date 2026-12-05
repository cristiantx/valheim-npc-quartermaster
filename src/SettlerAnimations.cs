using System.Linq;
using UnityEngine;
namespace ValheimNpcCompanions
{
    internal static class SettlerAnimations
    {
        internal static bool CanPlay(Animator animator, string name)
        { return animator && animator.parameters.Any(p => p.name == name && SettlerAnimationRules.Supported(p.type.ToString())); }
        internal static void Start(Animator animator, ZNetView view, string name)
        {
            if (!animator) return;
            var parameter = animator.parameters.FirstOrDefault(p => p.name == name);
            if (parameter == null) return;
            animator.ResetTrigger("emote_stop");
            if (parameter.type == AnimatorControllerParameterType.Trigger) animator.SetTrigger(name);
            else if (parameter.type == AnimatorControllerParameterType.Bool) SetBool(animator, view, name, true);
        }
        internal static void Stop(Animator animator, ZNetView view, string name)
        {
            if (!animator) return;
            var parameter = animator.parameters.FirstOrDefault(p => p.name == name);
            if (parameter == null) return;
            if (parameter.type == AnimatorControllerParameterType.Trigger) animator.ResetTrigger(name);
            else if (parameter.type == AnimatorControllerParameterType.Bool) SetBool(animator, view, name, false);
        }
        internal static void SetBool(Animator animator, ZNetView view, string name, bool value)
        {
            if (!animator) return;
            var sync = view && view.IsValid() && view.IsOwner() ? view.GetComponent<ZSyncAnimation>() : null;
            if (sync) {
                // Native SetBool returns early when the local animator already has
                // this value. Force a transition in the same call so its ZDO value
                // is also corrected after reload/ownership changes.
                animator.SetBool(name, !value);
                sync.SetBool(name, value);
            }
            animator.SetBool(name, value);
        }
    }
}
